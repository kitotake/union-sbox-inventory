using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

public enum UixLoad { Ok, NotFound, Unreadable }

public class UixLoadResult
{
	public UixLoad Status { get; set; }
	public string Message { get; set; }
	public UixSave Save { get; set; }
}

public class UixWeights
{
	public int Default { get; set; } = 1000;
	public Dictionary<string, int> Items { get; set; } = new Dictionary<string, int>();

	public int Of( string id ) => Math.Max( 0, Items != null && Items.TryGetValue( id, out var weight ) ? weight : Default );
}

/// <summary>
/// Sauvegarde sur le serveur, dans le dossier Data : deux copies alternées avec somme de contrôle.
/// Une lecture en échec n'est jamais confondue avec une absence de sauvegarde.
/// </summary>
public static class UixStore
{
	// Dossier distinct de la version C# : ses sauvegardes ne sont ni lues ni modifiées.
	public const string Root = "union-inventory-csx";

	public static string PathFor( long steamId ) => $"{Root}/characters/{steamId}.json";

	static ulong Checksum( string value )
	{
		ulong hash = 14695981039346656037UL;
		foreach ( char c in value ) hash = unchecked( (hash ^ c) * 1099511628211UL );
		return hash;
	}

	static UixSaveCopy ReadCopy( string path )
	{
		if ( !FileSystem.Data.FileExists( path ) ) return null;
		try
		{
			var copy = Json.Deserialize<UixSaveCopy>( FileSystem.Data.ReadAllText( path ) );
			if ( copy == null || copy.Data == null || copy.Sequence <= 0 ) return null;
			return Checksum( copy.Data ) == copy.Checksum ? copy : null;
		}
		catch ( Exception ) { return null; }
	}

	static bool AnyCopy( string path ) => FileSystem.Data.FileExists( path + ".0" ) || FileSystem.Data.FileExists( path + ".1" );

	static UixSaveCopy Latest( string path )
	{
		var a = ReadCopy( path + ".0" );
		var b = ReadCopy( path + ".1" );
		if ( a == null ) return b;
		if ( b == null ) return a;
		return a.Sequence >= b.Sequence ? a : b;
	}

	static bool IsValid( UixSave save, long steamId )
	{
		if ( save == null || save.Version != UixSave.CurrentVersion || save.SteamId != steamId ) return false;
		if ( save.Drawn < -1 || save.Drawn >= UixInventory.HandCount ) return false;
		return IsValidArea( save.Hands, UixInventory.HandCount ) && IsValidArea( save.Pocket, UixInventory.PocketCount )
			&& (save.Pack == null || (UixPacks.Find( save.PackTier ) != null && IsValidArea( save.Pack, UixPacks.Find( save.PackTier ).Slots )));
	}

	static bool IsValidArea( UixStack[] slots, int count )
	{
		if ( slots == null || slots.Length != count ) return false;
		foreach ( var stack in slots )
			if ( stack != null && (string.IsNullOrWhiteSpace( stack.Id ) || stack.Count <= 0) ) return false;
		return true;
	}

	/// <summary>Une sauvegarde de version 1 reçoit des poches vides et le sac de départ. Ses mains ne changent pas.</summary>
	static void Upgrade( UixSave save )
	{
		if ( save == null ) return;
		if ( save.Version == 1 )
		{
			save.Pocket = new UixStack[UixInventory.PocketCount];
			save.Pack = new UixStack[UixPacks.Find( UixPacks.Basic ).Slots];
			save.Version = UixSave.CurrentVersion;
		}
		// Avant les trois modèles de sac, il n'y avait que le sac de base.
		if ( save.Pack != null && save.PackTier == null ) save.PackTier = UixPacks.Basic;
	}

	public static UixLoadResult Load( long steamId )
	{
		try
		{
			if ( !Recover() ) return new UixLoadResult { Status = UixLoad.Unreadable, Message = "Un échange avec un coffre attend d'être terminé." };
			var path = PathFor( steamId );
			if ( !AnyCopy( path ) ) return new UixLoadResult { Status = UixLoad.NotFound };
			var copy = Latest( path );
			if ( copy == null ) return new UixLoadResult { Status = UixLoad.Unreadable, Message = "Les copies de sauvegarde sont illisibles." };
			var save = Json.Deserialize<UixSave>( copy.Data );
			Upgrade( save );
			if ( !IsValid( save, steamId ) ) return new UixLoadResult { Status = UixLoad.Unreadable, Message = "Contenu de sauvegarde invalide." };
			return new UixLoadResult { Status = UixLoad.Ok, Save = save };
		}
		catch ( Exception e )
		{
			return new UixLoadResult { Status = UixLoad.Unreadable, Message = e.Message };
		}
	}

	/// <summary>true seulement si la nouvelle copie a été relue et vérifiée.</summary>
	public static bool Write( long steamId, UixSave save ) => Recover() && WriteCopy( $"{Root}/characters", PathFor( steamId ), Json.Serialize( save ) );

	static bool WriteCopy( string folder, string path, string data )
	{
		string destination = null;
		try
		{
			var previous = Latest( path );
			// Deux copies présentes mais illisibles : écrire par-dessus effacerait la seule trace du joueur.
			if ( previous == null && AnyCopy( path ) ) return false;
			FileSystem.Data.CreateDirectory( folder );
			long sequence = (previous == null ? 0 : previous.Sequence) + 1;
			destination = path + (sequence % 2 == 0 ? ".0" : ".1");
			FileSystem.Data.WriteAllText( destination, Json.Serialize( new UixSaveCopy { Sequence = sequence, Data = data, Checksum = Checksum( data ) } ) );
			var written = ReadCopy( destination );
			if ( written == null || written.Sequence != sequence ) throw new InvalidOperationException( "Écriture incomplète." );
			return true;
		}
		catch ( Exception e )
		{
			Log.Error( $"[Union csx] Sauvegarde de {path} impossible : {e.Message}" );
			// L'appelant annule : cette copie douteuse ne doit pas pouvoir être relue.
			try { if ( destination != null && FileSystem.Data.FileExists( destination ) ) FileSystem.Data.DeleteFile( destination ); }
			catch ( Exception ) { }
			return false;
		}
	}

	// --- Coffres.

	const string JournalPath = Root + "/pending.json";

	static string ChestPath( string key ) => $"{Root}/chests/{key}.json";

	static ulong ChecksumOf( UixPending pending ) => Checksum( $"{pending.SteamId}|{pending.Key}|{pending.Save}|{pending.Chest}" );

	/// <summary>Termine un échange joueur / coffre interrompu. false : il reste à faire, rien d'autre ne doit être écrit ou lu d'ici là.</summary>
	static bool Recover()
	{
		try
		{
			if ( !FileSystem.Data.FileExists( JournalPath ) ) return true;
			var text = FileSystem.Data.ReadAllText( JournalPath );
			UixPending pending = null;
			try { pending = Json.Deserialize<UixPending>( text ); }
			catch ( Exception ) { }
			if ( pending == null || pending.Save == null || pending.Chest == null || !IsKey( pending.Key ) || ChecksumOf( pending ) != pending.Checksum )
			{
				// Coupure pendant l'écriture du journal : ni le joueur ni le coffre n'avaient encore changé.
				FileSystem.Data.WriteAllText( $"{JournalPath}.{DateTime.UtcNow.Ticks}.corrupt", text ?? "" );
				FileSystem.Data.DeleteFile( JournalPath );
				Log.Error( $"[Union csx] Échange avec un coffre incomplet, mis de côté : {JournalPath}.*.corrupt" );
				return true;
			}
			if ( !WriteCopy( $"{Root}/characters", PathFor( pending.SteamId ), pending.Save ) ) return false;
			if ( !WriteCopy( $"{Root}/chests", ChestPath( pending.Key ), pending.Chest ) ) return false;
			FileSystem.Data.DeleteFile( JournalPath );
			return true;
		}
		catch ( Exception e )
		{
			Log.Error( $"[Union csx] Échange avec un coffre en attente : {e.Message}" );
			return false;
		}
	}

	/// <summary>Une clé devient un nom de fichier : lettres, chiffres et tirets seulement.</summary>
	static bool IsKey( string key ) => !string.IsNullOrEmpty( key ) && key.Length <= 64 && key.All( x => (x >= '0' && x <= '9') || (x >= 'a' && x <= 'z') || x == '-' );

	/// <summary>Enregistre le joueur et le coffre ensemble : après une coupure, les deux ont changé ou aucun.</summary>
	public static bool WriteTransfer( long steamId, UixSave save, string key, UixChestSave chest )
	{
		if ( !IsKey( key ) || !Recover() ) return false;
		UixPending pending = null;
		try
		{
			pending = new UixPending { SteamId = steamId, Save = Json.Serialize( save ), Key = key, Chest = Json.Serialize( chest ) };
			pending.Checksum = ChecksumOf( pending );
			var journal = Json.Serialize( pending );
			FileSystem.Data.CreateDirectory( Root );
			FileSystem.Data.WriteAllText( JournalPath, journal );
			if ( FileSystem.Data.ReadAllText( JournalPath ) != journal ) throw new InvalidOperationException( "Écriture incomplète." );
		}
		catch ( Exception e )
		{
			Log.Error( $"[Union csx] Échange avec un coffre non enregistré : {e.Message}" );
			DropJournal();
			return false;
		}
		// Joueur non écrit : rien n'a encore changé, l'échange est annulé. Le laisser en attente bloquerait les sauvegardes de tous.
		if ( !WriteCopy( $"{Root}/characters", PathFor( steamId ), pending.Save ) ) return !DropJournal();
		// Joueur écrit : l'échange est acquis. Si le coffre échoue, le journal reste et sera rejoué.
		if ( WriteCopy( $"{Root}/chests", ChestPath( key ), pending.Chest ) ) DropJournal();
		return true;
	}

	/// <summary>false : le journal est toujours là et sera rejoué.</summary>
	static bool DropJournal()
	{
		try
		{
			if ( FileSystem.Data.FileExists( JournalPath ) ) FileSystem.Data.DeleteFile( JournalPath );
			return true;
		}
		catch ( Exception e )
		{
			Log.Error( $"[Union csx] Journal non effacé, il sera rejoué : {e.Message}" );
			return false;
		}
	}

	/// <summary>Contenu d'un coffre, vide s'il n'a jamais servi. null : il existe mais il est illisible.</summary>
	public static UixStack[] ReadChest( string key )
	{
		try
		{
			if ( !IsKey( key ) || !Recover() ) return null;
			var path = ChestPath( key );
			if ( !AnyCopy( path ) ) return new UixStack[UixChests.SlotCount];
			var copy = Latest( path );
			var save = copy == null ? null : Json.Deserialize<UixChestSave>( copy.Data );
			if ( save != null && save.Version == 1 && IsValidArea( save.Slots, UixChests.SlotCount ) ) return save.Slots;
		}
		catch ( Exception e ) { Log.Error( $"[Union csx] Coffre {key} : {e.Message}" ); }
		Log.Error( $"[Union csx] Coffre {key} illisible, laissé intact." );
		return null;
	}

	const string GroundPath = Root + "/ground.json";

	/// <summary>null : illisible. Le fichier est alors laissé intact et les réglages de départ servent.</summary>
	public static UixGroundFile ReadGround()
	{
		try
		{
			if ( !AnyCopy( GroundPath ) ) return new UixGroundFile();
			var copy = Latest( GroundPath );
			var file = copy == null ? null : Json.Deserialize<UixGroundFile>( copy.Data );
			if ( file != null && UixGroundFile.IsValid( file.BagMinutes ) && UixGroundFile.IsValid( file.ItemMinutes ) ) return file;
		}
		catch ( Exception e ) { Log.Error( $"[Union csx] {GroundPath} : {e.Message}" ); }
		Log.Error( $"[Union csx] {GroundPath} illisible : réglages de départ utilisés, fichier laissé intact." );
		return null;
	}

	public static bool WriteGround( UixGroundFile file ) => WriteCopy( Root, GroundPath, Json.Serialize( file ) );

	/// <summary>Sacs et objets restés au sol, toutes cartes confondues. null : pas lisible pour l'instant, à redemander.</summary>
	public static List<UixBag> ReadGroundBags()
	{
		if ( !Recover() ) return null;
		var bags = new List<UixBag>();
		var folder = $"{Root}/chests";
		if ( !FileSystem.Data.DirectoryExists( folder ) ) return bags;
		var keys = FileSystem.Data.FindFile( folder, UixGroundBags.Prefix + "*", false ).Select( x => x.Split( '.' )[0] ).Distinct().ToList();
		foreach ( var key in keys )
		{
			UixChestSave save = null;
			try
			{
				var copy = IsKey( key ) ? Latest( ChestPath( key ) ) : null;
				if ( copy != null ) save = Json.Deserialize<UixChestSave>( copy.Data );
			}
			catch ( Exception e ) { Log.Error( $"[Union csx] Sac {key} : {e.Message}" ); }
			if ( save != null && save.Gone ) { DeleteChest( key ); continue; }
			bool item = save != null && save.Tier == UixBag.ItemTier;
			var tier = save == null || item ? null : UixPacks.Find( save.Tier );
			if ( (tier == null && !item) || save.Version != 1 || save.Place == null || !IsValidArea( save.Slots, item ? 1 : tier.Slots ) || (item && save.Slots[0] == null) )
			{
				Log.Error( $"[Union csx] Sac ou objet au sol {key} illisible, laissé intact." );
				continue;
			}
			bags.Add( new UixBag { Key = key, Owner = save.Owner, Tier = tier, Item = item, Slots = save.Slots, Place = save.Place } );
		}
		return bags;
	}

	/// <summary>Efface une sauvegarde, la copie la plus ancienne d'abord : après une coupure, seule la bonne peut rester.</summary>
	public static void DeleteChest( string key )
	{
		if ( !IsKey( key ) ) return;
		try
		{
			var path = ChestPath( key );
			var a = ReadCopy( path + ".0" );
			var b = ReadCopy( path + ".1" );
			bool firstIsNewer = a != null && (b == null || a.Sequence >= b.Sequence);
			foreach ( var file in firstIsNewer ? new[] { path + ".1", path + ".0" } : new[] { path + ".0", path + ".1" } )
				if ( FileSystem.Data.FileExists( file ) ) FileSystem.Data.DeleteFile( file );
		}
		catch ( Exception e ) { Log.Error( $"[Union csx] Sac {key} non effacé : {e.Message}" ); }
	}

	const string ChestsPath = Root + "/chests.json";

	/// <summary>Liste des coffres placés. null : fichier présent mais illisible.</summary>
	public static UixChestFile ReadChests()
	{
		try
		{
			if ( !FileSystem.Data.FileExists( ChestsPath ) ) return new UixChestFile();
			var file = Json.Deserialize<UixChestFile>( FileSystem.Data.ReadAllText( ChestsPath ) );
			if ( file != null && file.Chests != null && file.Chests.All( x => x != null && x.Place != null && x.JobIds != null && IsKey( x.Id ) ) ) return file;
		}
		catch ( Exception e ) { Log.Error( $"[Union csx] {ChestsPath} : {e.Message}" ); }
		Log.Error( $"[Union csx] {ChestsPath} illisible : aucun coffre, fichier laissé intact." );
		return null;
	}

	public static bool WriteChests( UixChestFile file )
	{
		try
		{
			FileSystem.Data.CreateDirectory( Root );
			FileSystem.Data.WriteAllText( ChestsPath, Json.Serialize( file ) );
			return true;
		}
		catch ( Exception e ) { Log.Error( $"[Union csx] Coffres non enregistrés : {e.Message}" ); return false; }
	}

	const string AlivePath = Root + "/alive.txt";

	/// <summary>Dernier instant connu où le serveur précédent tournait (0 si inconnu).</summary>
	public static long ReadAlive()
	{
		try
		{
			if ( !FileSystem.Data.FileExists( AlivePath ) ) return 0;
			return long.TryParse( FileSystem.Data.ReadAllText( AlivePath ), out var ticks ) ? ticks : 0;
		}
		catch ( Exception ) { return 0; }
	}

	public static void WriteAlive( long utcTicks )
	{
		try
		{
			FileSystem.Data.CreateDirectory( Root );
			FileSystem.Data.WriteAllText( AlivePath, utcTicks.ToString() );
		}
		catch ( Exception e ) { Log.Warning( $"[Union csx] Témoin d'activité non écrit : {e.Message}" ); }
	}

	const string WeightsPath = Root + "/item-weights.json";

	/// <summary>Poids des armes DXRP, qui n'en ont pas : fichier Data du serveur, « Default » puis un poids par identifiant.</summary>
	public static UixWeights ReadWeights()
	{
		try
		{
			if ( FileSystem.Data.FileExists( WeightsPath ) )
			{
				var weights = Json.Deserialize<UixWeights>( FileSystem.Data.ReadAllText( WeightsPath ) );
				if ( weights != null ) return weights;
			}
		}
		catch ( Exception e ) { Log.Warning( $"[Union csx] {WeightsPath} illisible, poids par défaut utilisé : {e.Message}" ); }
		return new UixWeights();
	}

	const string InfosPath = Root + "/item-infos.json";

	/// <summary>Rareté et légalité réglées dans F7.</summary>
	public static Dictionary<string, UixInfo> ReadInfos()
	{
		try
		{
			if ( FileSystem.Data.FileExists( InfosPath ) )
			{
				var infos = Json.Deserialize<Dictionary<string, UixInfo>>( FileSystem.Data.ReadAllText( InfosPath ) );
				if ( infos != null ) return infos;
			}
		}
		catch ( Exception e ) { Log.Warning( $"[Union csx] {InfosPath} illisible, raretés par défaut utilisées : {e.Message}" ); }
		return new Dictionary<string, UixInfo>();
	}

	public static bool WriteInfos( Dictionary<string, UixInfo> infos )
	{
		try
		{
			FileSystem.Data.CreateDirectory( Root );
			FileSystem.Data.WriteAllText( InfosPath, Json.Serialize( infos ) );
			return true;
		}
		catch ( Exception e ) { Log.Error( $"[Union csx] Raretés non enregistrées : {e.Message}" ); return false; }
	}

	const string ShopPath = Root + "/shop.json";

	/// <summary>null : le fichier existe mais il est illisible. L'appelant ne doit alors rien écrire par-dessus.</summary>
	public static UixShopFile ReadShop()
	{
		try
		{
			if ( !FileSystem.Data.FileExists( ShopPath ) ) return new UixShopFile();
			var shop = Json.Deserialize<UixShopFile>( FileSystem.Data.ReadAllText( ShopPath ) );
			if ( shop != null && shop.Prices != null && shop.Sellers != null ) return shop;
		}
		catch ( Exception e ) { Log.Error( $"[Union csx] {ShopPath} : {e.Message}" ); }
		Log.Error( $"[Union csx] {ShopPath} illisible : vendeurs fermés, fichier laissé intact." );
		return null;
	}

	public static bool WriteShop( UixShopFile shop )
	{
		try
		{
			FileSystem.Data.CreateDirectory( Root );
			FileSystem.Data.WriteAllText( ShopPath, Json.Serialize( shop ) );
			return true;
		}
		catch ( Exception e ) { Log.Error( $"[Union csx] Vendeurs et prix non enregistrés : {e.Message}" ); return false; }
	}

	const string PermissionPath = Root + "/admin-permission.txt";
	public const string DefaultPermission = "union-inventory.admin";

	/// <summary>Permission de rang exigée. Un fichier Data du serveur permet d'indiquer l'identifiant exact du portail DXRP.</summary>
	public static string AdminPermission()
	{
		try
		{
			if ( FileSystem.Data.FileExists( PermissionPath ) )
			{
				var custom = FileSystem.Data.ReadAllText( PermissionPath ).Trim();
				if ( custom.Length > 0 ) return custom;
			}
		}
		catch ( Exception ) { }
		return DefaultPermission;
	}
}
