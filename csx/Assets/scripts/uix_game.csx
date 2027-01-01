using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Sandbox;
using Dxura.RP.Game;
using Dxura.RP.Shared;

/// <summary>Arme que le joueur tient et qui peut être rangée.</summary>
public class UixHeld
{
	public string Id { get; set; }
	public string Label { get; set; }
	public string Data { get; set; }
}

public class UixWeaponState
{
	public int Ammo { get; set; } = -1;
	public int Reserve { get; set; } = -1;
	public Guid MarketItemId { get; set; }
	public Guid SkinId { get; set; }
	/// <summary>Numéro de série posé par un autre module (Union Weapons). Null sans lui.</summary>
	public string Serial { get; set; }
}

/// <summary>
/// Breen refuse « await » dans un try : on attend la fin de la tâche, puis on regarde son état.
/// GameTask et Task.Delay n'existent pas dans Breen : l'erreur n'apparaît qu'à l'exécution. TaskSource, lui, est exposé aux scripts.
/// </summary>
public static class UixTasks
{
	public static async Task<bool> No() { return false; }

	/// <summary>1 réussi, 0 refusé, -1 issue inconnue.</summary>
	public static async Task<int> Try( Func<Task<bool>> operation )
	{
		Task<bool> task = null;
		try { task = operation(); }
		catch ( Exception e ) { Log.Error( $"[Union csx] Paiement interrompu : {e.Message}" ); }
		if ( task == null ) return -1;
		if ( !task.IsCompleted )
		{
			// WhenAny rend la main quand la tâche est finie, même en échec, sans relancer son erreur.
			var tasks = new Task[] { task };
			Task wait = TaskSource.Create( CancellationToken.None ).WhenAny( tasks );
			await wait;
		}
		if ( !task.IsCompletedSuccessfully )
		{
			Log.Error( $"[Union csx] Paiement interrompu : {(task.Exception == null ? "annulé" : task.Exception.InnerException.Message)}" );
			return -1;
		}
		bool ok = await task;
		return ok ? 1 : 0;
	}
}

/// <summary>
/// Tout ce que l'inventaire demande au mode de jeu. Les méthodes virtuelles permettent aux tests
/// de remplacer DXRP ; en jeu, seule UixDxrpGame est utilisée.
/// </summary>
public class UixGame
{
	public virtual List<long> Players() => new List<long>();
	public virtual string NameOf( long steamId ) => steamId.ToString();
	public virtual bool CanAct( long steamId ) => false;
	public virtual bool HasPermission( long steamId, string permission ) => false;
	public virtual void Notify( long steamId, string message, bool success ) { }

	public readonly UixCatalog Catalog = new UixCatalog();

	/// <summary>Caractéristiques d'une pile. Jamais null : une arme dont l'addon a disparu garde sa case.</summary>
	public virtual UixItem Describe( UixStack stack ) => Catalog.Find( stack.Id ) ?? new UixItem
	{
		Id = stack.Id, Label = stack.Label, Category = "Équipement", Weight = 1000, Usable = true, IsWeapon = true
	};
	/// <summary>Où poser le sac ou l'objet de ce joueur. thrown : devant lui, sinon à côté du corps. null : pas de place.</summary>
	public virtual UixSellerSpot BagPlace( long steamId, bool thrown ) => null;
	/// <summary>Fait apparaître un sac, ou un objet seul (bag.Item). false : pas maintenant, à réessayer.</summary>
	public virtual bool SpawnBag( UixBag bag ) => false;
	public virtual bool BagExists( UixBag bag ) => bag.Target.IsValid();
	/// <summary>Chance, en pourcentage, que l'arme tenue tombe à la mort.</summary>
	public virtual double DeathDropChance() => 50;
	public virtual double Roll() => Random.Shared.NextDouble();

	readonly Dictionary<string, UixInfo> _infos = UixStore.ReadInfos();
	/// <summary>Rareté et légalité : réglage de F7, sinon valeur par défaut de l'objet.</summary>
	public UixInfo InfoOf( UixItem item ) => _infos.GetValueOrDefault( item.Id ) ?? new UixInfo { Rarity = item.Rarity, Illegal = item.Illegal };

	public bool SetInfo( string itemId, UixInfo info )
	{
		var previous = _infos.GetValueOrDefault( itemId );
		_infos[itemId] = info;
		if ( UixStore.WriteInfos( _infos ) ) return true;
		if ( previous == null ) _infos.Remove( itemId );
		else _infos[itemId] = previous;
		return false;
	}

	/// <summary>Objets réglables dans F7.</summary>
	public virtual List<UixItem> AllItems() => Catalog.Items;

	// --- Argent et vendeurs.

	/// <summary>false : argent désactivé ou gelé par DXRP. Rien ne se vend alors.</summary>
	public virtual bool EconomyOpen() => false;
	public virtual long Bank( long steamId ) => 0;
	public virtual long Wallet( long steamId ) => 0;
	/// <summary>false : rien n'a été débité.</summary>
	public virtual Task<bool> Charge( long steamId, int amount, string reason, bool bank ) => UixTasks.No();
	/// <summary>Rembourse, même un joueur déjà parti.</summary>
	public virtual Task<bool> Credit( long steamId, int amount, string reason, bool bank ) => UixTasks.No();
	public virtual string MapName() => "";
	/// <summary>Emplacement devant le joueur, tourné vers lui. null : pas de place.</summary>
	public virtual UixSellerSpot PlaceAhead( long steamId ) => null;
	/// <summary>Crée le vendeur dans le monde. null : échec.</summary>
	public virtual GameObject SpawnSeller( UixSellerSpot spot ) => null;
	public virtual float DistanceTo( long steamId, UixSellerSpot spot ) => 0;
	public virtual GameObject SpawnChest( UixSellerSpot place, string label ) => null;
	/// <summary>Métiers du mode de jeu.</summary>
	public virtual List<UixJob> Jobs() => new List<UixJob>();
	/// <summary>Identifiant du métier actuel, null si inconnu.</summary>
	public virtual string JobOf( long steamId ) => null;

	/// <summary>Le joueur est-il assez près de cet objet, sans mur entre les deux ?</summary>
	public virtual bool CanReach( long steamId, GameObject target ) => true;
	/// <summary>L'arme sortie est-elle celle que le joueur tient (et non rangée à la ceinture) ?</summary>
	public virtual bool InHand( long steamId, string itemId ) => true;
	public virtual void TakeInHand( long steamId, string itemId ) { }

	/// <summary>Arme tenue, jetable, donc appartenant encore à DXRP. null si rien à ranger.</summary>
	public virtual UixHeld Held( long steamId ) => null;
	/// <summary>Retire à DXRP l'arme tenue. true si elle n'existe plus côté DXRP.</summary>
	public virtual bool RemoveHeld( long steamId, string itemId ) => false;
	/// <summary>Le joueur porte-t-il déjà cette arme, d'où qu'elle vienne ?</summary>
	public virtual bool Has( long steamId, string itemId ) => false;
	/// <summary>Met en main une copie non jetable de l'arme rangée.</summary>
	public virtual bool Draw( long steamId, string itemId, string data ) => false;
	/// <summary>État actuel de la copie en main, null si elle n'existe plus.</summary>
	public virtual string ReadDrawn( long steamId, string itemId ) => null;
	public virtual bool Holster( long steamId, string itemId ) => false;
	/// <summary>Supprime un exemplaire jetable, rendu par un instantané DXRP alors qu'il est déjà rangé.</summary>
	public virtual bool RemoveLoose( long steamId, string itemId ) => false;
	/// <summary>Âge maximal, en secondes, de l'instantané que DXRP peut recharger.</summary>
	public virtual double SnapshotAge() => 0;
}

/// <summary>Liaison réelle avec DXRP. Chaque appel a été vérifié dans package.dxura.rp.dll.</summary>
public class UixDxrpGame : UixGame
{
	const string Prefix = "dxrp:equipment/";

	readonly UixWeights _weights = UixStore.ReadWeights();

	static Player Find( long steamId ) => GameUtils.GetPlayerById( steamId );

	static string IdOf( Equipment equipment ) => IdOf( equipment.Resource );

	static string IdOf( GameModeEquipmentDto resource )
	{
		// Breen ne trouve pas les méthodes d'extension de DXRP sur un DTO : appel direct de la classe statique.
		var content = resource == null ? null : GameModeEquipmentDtoExtensions.Content( resource );
		return content == null || content.AddonContentId == Guid.Empty ? null : Prefix + content.AddonContentId.ToString( "N" );
	}

	static GameModeEquipmentDto Resolve( string itemId )
	{
		if ( itemId == null || !itemId.StartsWith( Prefix ) ) return null;
		if ( !Guid.TryParse( itemId.Substring( Prefix.Length ), out var id ) ) return null;
		var content = GameModeAddonContents.FindByAddonContentId( id );
		return content == null ? null : GameModeEquipments.FindById( content.Id );
	}

	static Equipment FindEquipment( Player player, string itemId )
	{
		var resource = Resolve( itemId );
		if ( resource == null || !player.IsValid() ) return null;
		return player.Equipment.FirstOrDefault( x => x.IsValid() && x.Enabled && x.EquipmentId == resource.GameModeAddonContentId );
	}

	static AmmoComponent AmmoOf( Equipment equipment ) =>
		equipment.Components.Get<AmmoComponent>( FindMode.EverythingInSelfAndDescendants );

	// Étiquettes lues et posées par un module de numéros de série : serie-<numéro>, serie-aucune (sortie d'ici sans numéro),
	// serie-rangee (vient d'entrer ici). Simple convention : sans ce module, elles ne changent rien.
	const string SerialTag = "serie-";
	const string NoSerialTag = "serie-aucune";
	const string StoredTag = "serie-rangee";

	static string SerialOf( Equipment equipment )
	{
		var tag = equipment.GameObject.Tags.TryGetAll().FirstOrDefault( x => x.StartsWith( SerialTag ) && x != NoSerialTag && x != StoredTag );
		return tag == null ? null : tag.Substring( SerialTag.Length );
	}

	public static void MarkDrawn( Equipment equipment, string data )
	{
		UixWeaponState state = null;
		try { if ( !string.IsNullOrEmpty( data ) ) state = Json.Deserialize<UixWeaponState>( data ); }
		catch ( Exception e ) { Log.Warning( $"[Union csx] Numéro de série illisible : {e.Message}" ); }
		equipment.GameObject.Tags.Add( state == null || string.IsNullOrEmpty( state.Serial ) ? NoSerialTag : SerialTag + state.Serial );
	}

	public static string Capture( Equipment equipment )
	{
		var state = new UixWeaponState();
		state.Serial = SerialOf( equipment );
		state.MarketItemId = equipment.MarketItemId;
		if ( !equipment.SkinForced ) state.SkinId = equipment.SkinId;
		var ammo = AmmoOf( equipment );
		if ( ammo.IsValid() )
		{
			state.Ammo = ammo.Ammo;
			state.Reserve = ammo.ReserveAmmo;
		}
		return Json.Serialize( state );
	}

	static void Restore( Equipment equipment, string data )
	{
		if ( string.IsNullOrEmpty( data ) ) return;
		var state = Json.Deserialize<UixWeaponState>( data );
		if ( state == null ) return;
		equipment.MarketItemId = state.MarketItemId;
		if ( state.SkinId != Guid.Empty )
		{
			equipment.SkinId = state.SkinId;
			equipment.SkinCarried = true;
		}
		var ammo = AmmoOf( equipment );
		if ( ammo.IsValid() && state.Ammo >= 0 && state.Reserve >= 0 )
			// Pas de plafond sur le chargeur : un chargeur plus grand (Union Weapons) n'est remonté qu'un instant plus tard.
			ammo.UpdateAmmoValues( state.Ammo, Math.Clamp( state.Reserve, 0, ammo.MaxReserveAmmo ) );
	}

	public override List<long> Players() => GameUtils.Players.Where( x => x.IsValid() ).Select( x => x.SteamId ).ToList();

	public override string NameOf( long steamId )
	{
		var player = Find( steamId );
		return player.IsValid() ? player.DisplayName : steamId.ToString();
	}

	public override bool CanAct( long steamId )
	{
		var player = Find( steamId );
		return player.IsValid() && !player.IsDead && !player.Restricted && !player.IsEmoting && !player.HasStatus( Constants.StunStatus );
	}

	public override bool HasPermission( long steamId, string permission ) => RankSystem.HasPermission( steamId, permission );

	public override void Notify( long steamId, string message, bool success )
	{
		var player = Find( steamId );
		if ( !player.IsValid() ) return;
		if ( message.IndexOf( '#' ) >= 0 )
		{
			// Serveur dédié : ce nom n'est pas traduit ici, le joueur s'en charge.
			var service = player.Scene.GetAllComponents<UixService>().FirstOrDefault( x => x.Host != null );
			var connection = Connection.All.FirstOrDefault( x => UixService.IdOf( x ) == steamId );
			if ( !service.IsValid() || connection == null ) return;
			using ( Rpc.FilterInclude( connection ) ) service.ReceiveNotice( steamId, message, success );
			return;
		}
		// Breen ne trouve pas les méthodes d'extension à paramètre facultatif : appel direct.
		if ( success ) PlayerExtensions.Success( player, message, 5f );
		else PlayerExtensions.Error( player, message, 5f );
	}

	public override UixItem Describe( UixStack stack )
	{
		var known = Catalog.Find( stack.Id );
		if ( known != null ) return known;
		var item = new UixItem { Id = stack.Id, Label = stack.Label, Category = "Équipement", Weight = _weights.Of( stack.Id ), Usable = true, IsWeapon = true };
		var resource = Resolve( stack.Id );
		if ( resource == null )
		{
			item.Description = "Objet indisponible (extension absente).";
			return item;
		}
		item.Description = GameModeEquipmentDtoExtensions.DisplayDescription( resource ) ?? "";
		item.Icon = GameModeEquipmentDtoExtensions.DisplayIcon( resource ) ?? "";
		return item;
	}

	/// <summary>Le même réglage que DXRP applique aux armes qui ne viennent pas de l'inventaire (50 % par défaut).</summary>
	public override double DeathDropChance()
	{
		var config = Config.Current;
		if ( config == null || config.Game == null ) return 50;
		return config.Game.DropWeaponOnDeath ? config.Game.DropWeaponOnDeathChance : 0;
	}

	public override List<UixItem> AllItems()
	{
		var all = Catalog.Items.ToList();
		foreach ( var resource in GameModeEquipments.All )
		{
			var id = IdOf( resource );
			if ( id == null || resource.GameModeAddonContentId == Constants.HandsEquipmentId || all.Any( x => x.Id == id ) ) continue;
			all.Add( new UixItem { Id = id, Label = GameModeEquipmentDtoExtensions.DisplayName( resource ), IsWeapon = true } );
		}
		return all;
	}

	public override bool InHand( long steamId, string itemId )
	{
		var player = Find( steamId );
		var equipment = FindEquipment( player, itemId );
		return equipment.IsValid() && player.CurrentEquipment == equipment;
	}

	// DXRP répond « réussi » sans rien débiter quand l'argent est désactivé : tout serait gratuit.
	public override bool EconomyOpen()
	{
		if ( Config.Current == null || !Config.Current.Game.MoneyEnabled ) return false;
		var admin = SingletonComponent<AdminSystem>.Current;
		return !admin.IsValid() || !admin.EconomyFrozen;
	}

	public override long Bank( long steamId )
	{
		var player = Find( steamId );
		return player.IsValid() ? (long)player.BankBalance : 0;
	}

	public override long Wallet( long steamId )
	{
		var player = Find( steamId );
		return player.IsValid() ? (long)player.WalletBalance : 0;
	}

	public override async Task<bool> Charge( long steamId, int amount, string reason, bool bank )
	{
		var player = Find( steamId );
		if ( amount <= 0 || !player.IsValid() || !player.IsConnected ) return false;
		return await player.ChargeHost( (uint)amount, reason, bank );
	}

	public override async Task<bool> Credit( long steamId, int amount, string reason, bool bank )
	{
		if ( amount <= 0 ) return false;
		return await GameUtils.CreditAsync( steamId, (uint)amount, reason, bank );
	}

	public override string MapName() => Networking.MapName ?? "";

	public override UixSellerSpot PlaceAhead( long steamId )
	{
		var player = Find( steamId );
		if ( !player.IsValid() ) return null;
		var forward = Facing( player ).Forward;
		if ( !FindPlace( player, new[] { forward }, out var place ) ) return null;
		// La recherche s'arrête un peu au-dessus du sol : on descend jusqu'à lui.
		var ground = player.Scene.Trace.Ray( place, place + Vector3.Down * 20f ).IgnoreGameObjectHierarchy( player.GameObject ).IgnoreDynamic().Run();
		if ( ground.Hit ) place = ground.EndPosition;
		return new UixSellerSpot
		{
			Id = Guid.NewGuid().ToString( "N" ), Map = MapName(), X = place.x, Y = place.y, Z = place.z,
			Yaw = Rotation.LookAt( forward * -1f ).Yaw()
		};
	}

	static Vector3 PositionOf( UixSellerSpot spot ) => new Vector3( spot.X, spot.Y, spot.Z );

	public override float DistanceTo( long steamId, UixSellerSpot spot )
	{
		var player = Find( steamId );
		return player.IsValid() ? Vector3.DistanceBetween( player.WorldPosition, PositionOf( spot ) ) : 0f;
	}

	public override List<UixJob> Jobs() =>
		GameModeJobs.All.Select( x => new UixJob { Id = x.Id.ToString( "N" ), Name = GameModeJobDtoExtensions.DisplayName( x ) } ).ToList();

	public override string JobOf( long steamId )
	{
		var player = Find( steamId );
		return !player.IsValid() || player.Job == null ? null : player.Job.Id.ToString( "N" );
	}

	public override GameObject SpawnChest( UixSellerSpot place, string label )
	{
		GameObject chest = null;
		try
		{
			var model = Model.Load( "models/sbox/industrial/lockers/locker_single.vmdl" );
			var bounds = model.Bounds;
			chest = new GameObject( false, label );
			chest.WorldPosition = PositionOf( place );
			chest.WorldRotation = Rotation.FromYaw( place.Yaw );
			// Le modèle est recentré et posé sur le sol, quelle que soit son origine.
			var shape = new GameObject( true, "Modèle" );
			shape.Parent = chest;
			shape.LocalPosition = new Vector3( -bounds.Center.x, -bounds.Center.y, -bounds.Mins.z );
			shape.Components.Create<ModelRenderer>().Model = model;
			// Le casier est livré sans sa porte : elle se pose fermée sur sa face avant.
			var door = new GameObject( true, "Porte" );
			door.Parent = shape;
			door.LocalPosition = new Vector3( 9f, 6.53f, 38.5f );
			door.Components.Create<ModelRenderer>().Model = Model.Load( "models/sbox/industrial/lockers/locker_door.vmdl" );
			var box = chest.Components.Create<BoxCollider>();
			box.Scale = bounds.Size;
			box.Center = new Vector3( 0f, 0f, bounds.Size.z * 0.5f );
			box.Static = true;
			chest.Components.Create<UixWorldChest>().Label = label;
			chest.Enabled = true;
			chest.NetworkSpawn();
			return chest;
		}
		catch ( Exception e )
		{
			if ( chest.IsValid() ) chest.Destroy();
			Log.Error( $"[Union csx] Coffre non créé : {e.Message}" );
			return null;
		}
	}

	public override GameObject SpawnSeller( UixSellerSpot spot )
	{
		GameObject seller = null;
		try
		{
			seller = new GameObject( false, "Vendeur Union" );
			seller.WorldPosition = PositionOf( spot );
			seller.WorldRotation = Rotation.FromYaw( spot.Yaw );
			var box = seller.Components.Create<BoxCollider>();
			box.Scale = new Vector3( 26f, 26f, 72f );
			box.Center = new Vector3( 0f, 0f, 36f );
			box.Static = true;
			seller.Components.Create<UixSeller>().Black = spot.Black;
			seller.Enabled = true;
			seller.NetworkSpawn();
			return seller;
		}
		catch ( Exception e )
		{
			if ( seller.IsValid() ) seller.Destroy();
			Log.Error( $"[Union csx] Vendeur non créé : {e.Message}" );
			return null;
		}
	}

	public override void TakeInHand( long steamId, string itemId )
	{
		var player = Find( steamId );
		var equipment = FindEquipment( player, itemId );
		if ( equipment.IsValid() ) player.Switch( equipment );
	}

	public override bool CanReach( long steamId, GameObject target )
	{
		var player = Find( steamId );
		if ( !player.IsValid() || !target.IsValid() || Vector3.DistanceBetween( player.WorldPosition, target.WorldPosition ) > UixWorldItem.Reach ) return false;
		var hit = player.Scene.Trace.Ray( player.WorldPosition + Vector3.Up * 48f, target.WorldPosition + Vector3.Up * 4f ).IgnoreDynamic().IgnoreGameObjectHierarchy( player.GameObject ).Run();
		return !hit.Hit || hit.GameObject == target;
	}

	/// <summary>
	/// Cherche une place libre autour du joueur, sans traverser un mur. Les objets mobiles sont ignorés : à la mort,
	/// DXRP a déjà posé le cadavre à l'endroit même d'où part la recherche.
	/// </summary>
	/// <summary>Direction du regard, à plat. L'objet du joueur, lui, ne tourne pas avec la vue.</summary>
	static Rotation Facing( Player player )
	{
		if ( !player.HasValidAimOrigin ) return player.WorldRotation;
		var look = player.AimRay.Forward;
		// Cette valeur vient du client : la comparaison écarte aussi une direction qui n'est pas un nombre.
		float flat = look.x * look.x + look.y * look.y;
		return flat > 0.0001f && flat < 4f ? Rotation.LookAt( new Vector3( look.x, look.y, 0f ) ) : player.WorldRotation;
	}

	static bool FindPlace( Player player, Vector3[] directions, out Vector3 place )
	{
		place = player.WorldPosition;
		var start = player.WorldPosition + Vector3.Up * 32f;
		foreach ( var direction in directions )
		{
			var ahead = player.Scene.Trace.Ray( start, start + direction * 60f ).Radius( 4f ).IgnoreDynamic().IgnoreGameObjectHierarchy( player.GameObject ).Run();
			if ( ahead.StartedSolid ) continue;
			var candidate = ahead.Hit ? ahead.EndPosition - direction * 6f : ahead.EndPosition;
			var ground = player.Scene.Trace.Ray( candidate + Vector3.Up * 16f, candidate - Vector3.Up * 96f ).Radius( 4f ).IgnoreDynamic().IgnoreGameObjectHierarchy( player.GameObject ).Run();
			if ( !ground.Hit || ground.StartedSolid ) continue;
			place = ground.EndPosition;
			return true;
		}
		return false;
	}

	/// <summary>Objet physique au sol. Le modèle est centré : un sac est dessiné à hauteur de dos, pas à son origine.</summary>
	static GameObject CreateAt( string name, Model model, Vector3 place, Color tint )
	{
		var root = new GameObject( false, name );
		var bounds = model.Bounds;
		float largest = Math.Max( bounds.Size.x, Math.Max( bounds.Size.y, bounds.Size.z ) );
		float scale = largest > 40f ? 40f / largest : 1f;
		var size = bounds.Size * scale;
		root.WorldPosition = place + Vector3.Up * (size.z * 0.5f + 2f);
		var shape = new GameObject( true, "Modèle" );
		shape.Parent = root;
		shape.LocalScale = new Vector3( scale, scale, scale );
		shape.LocalPosition = bounds.Center * -scale;
		var renderer = shape.Components.Create<ModelRenderer>();
		renderer.Model = model;
		renderer.Tint = tint;
		root.Components.Create<BoxCollider>().Scale = size;
		root.Components.Create<Rigidbody>();
		return root;
	}

	GameObject CreateItem( UixBag bag )
	{
		var stack = bag.Slots[0];
		var resource = Resolve( stack.Id );
		var item = Describe( stack );
		Model model = resource == null ? null : GameModeEquipmentDtoExtensions.GetWorldModel( resource );
		if ( model == null ) model = Model.Load( item.EquipsPack ? UixPackLook.ModelPath : "models/dev/box.vmdl" );
		var dropped = CreateAt( stack.Label, model, PositionOf( bag.Place ), item.EquipsPack ? UixPackLook.Tint( item.PackTier ) : Color.White );
		dropped.Components.Create<UixWorldItem>().Fill( bag );
		return dropped;
	}

	public override UixSellerSpot BagPlace( long steamId, bool thrown )
	{
		var player = Find( steamId );
		if ( !player.IsValid() ) return null;
		var facing = Facing( player );
		var forward = facing.Forward;
		var right = facing.Right;
		// Sans place autour (mort en l'air, recoin), le sac tombe à l'endroit de la mort.
		if ( !FindPlace( player, thrown ? new[] { forward, right, right * -1f, forward * -1f } : new[] { right, right * -1f, forward * -1f, forward }, out var place )
			&& thrown ) return null;
		return new UixSellerSpot { Id = Guid.NewGuid().ToString( "N" ), Map = MapName(), X = place.x, Y = place.y, Z = place.z, Yaw = facing.Yaw() };
	}

	public override bool SpawnBag( UixBag bag )
	{
		// Au démarrage, DXRP n'a pas encore chargé ses armes : sans elles, l'objet apparaîtrait sous la forme d'une caisse.
		if ( bag.Item && Config.Current == null ) return false;
		GameObject dropped = null;
		try
		{
			if ( bag.Item ) dropped = CreateItem( bag );
			else
			{
				dropped = CreateAt( bag.Tier.Label, Model.Load( UixPackLook.ModelPath ), PositionOf( bag.Place ), UixPackLook.Tint( bag.Tier.Id ) );
				dropped.Components.Create<UixWorldBag>().Fill( bag );
			}
			dropped.WorldRotation = Rotation.FromYaw( bag.Place.Yaw );
			dropped.Enabled = true;
			dropped.NetworkSpawn();
			return true;
		}
		catch ( Exception e )
		{
			if ( dropped.IsValid() ) dropped.Destroy();
			Log.Error( $"[Union csx] Sac ou objet pas encore apparu : {e.Message}" );
			return false;
		}
	}

	static Equipment Storable( Player player )
	{
		if ( !player.IsValid() ) return null;
		var equipment = player.CurrentEquipment;
		// CanDrop faux : arme de métier, ou copie sortie de l'inventaire. La ranger la dupliquerait.
		if ( !equipment.IsValid() || !equipment.Enabled || !equipment.CanDrop ) return null;
		if ( equipment.EquipmentId == Constants.HandsEquipmentId || !player.Equipment.Contains( equipment ) ) return null;
		return equipment;
	}

	public override UixHeld Held( long steamId )
	{
		var equipment = Storable( Find( steamId ) );
		if ( !equipment.IsValid() ) return null;
		var id = IdOf( equipment );
		if ( id == null ) return null;
		// Seules les munitions sont sauvegardées. Un autre état (jerrican entamé...) serait perdu : il doit être neuf.
		var prefab = GameObject.GetPrefab( GameModeEquipmentDtoExtensions.PrefabPath( equipment.Resource ) );
		if ( !prefab.IsValid() ) return null;
		foreach ( var state in equipment.Components.GetAll<IDroppedWeaponState>( FindMode.EverythingInSelfAndDescendants ) )
			if ( !(state is AmmoComponent) && !state.IsAsGoodAsNew( prefab ) ) return null;
		return new UixHeld { Id = id, Label = GameModeEquipmentDtoExtensions.DisplayName( equipment.Resource ), Data = Capture( equipment ) };
	}

	// RemoveEquipment détruit l'objet puis le désactive : une erreur tardive peut survenir alors que l'arme est déjà partie.
	static bool Remove( Player player, Equipment equipment )
	{
		try { player.RemoveEquipment( equipment ); }
		catch ( Exception e ) { Log.Warning( $"[Union csx] Retrait d'arme DXRP en erreur : {e.Message}" ); }
		return !equipment.IsValid() || !equipment.Enabled || !player.Equipment.Contains( equipment );
	}

	// L'arme reste dans l'inventaire avec son numéro : le dire au module qui suit les numéros.
	static bool RemoveStored( Player player, Equipment equipment )
	{
		var tags = equipment.GameObject.Tags;
		tags.Add( StoredTag );
		if ( Remove( player, equipment ) ) return true;
		tags.Remove( StoredTag );
		return false;
	}

	public override bool RemoveHeld( long steamId, string itemId )
	{
		var player = Find( steamId );
		var equipment = Storable( player );
		if ( !equipment.IsValid() || IdOf( equipment ) != itemId ) return false;
		return RemoveStored( player, equipment );
	}

	public override bool Has( long steamId, string itemId ) => FindEquipment( Find( steamId ), itemId ).IsValid();

	public override bool Draw( long steamId, string itemId, string data )
	{
		var player = Find( steamId );
		var resource = Resolve( itemId );
		if ( !player.IsValid() || resource == null || player.HasEquipment( resource ) ) return false;
		if ( player.CanTake( resource ) != Player.PickupResult.Pickup ) return false;
		// canDrop faux : DXRP ne peut ni la jeter, ni l'enregistrer dans ses instantanés. Elle reste à l'inventaire.
		try { player.GiveHost( resource, true, false ); }
		catch ( Exception e ) { Log.Error( $"[Union csx] Don d'arme en erreur : {e.Message}" ); }
		var equipment = FindEquipment( player, itemId );
		if ( !equipment.IsValid() ) return false;
		MarkDrawn( equipment, data );
		try { Restore( equipment, data ); }
		catch ( Exception e ) { Log.Error( $"[Union csx] État de l'arme non restauré : {e.Message}" ); }
		return true;
	}

	public override string ReadDrawn( long steamId, string itemId )
	{
		var equipment = FindEquipment( Find( steamId ), itemId );
		return equipment.IsValid() && !equipment.CanDrop ? Capture( equipment ) : null;
	}

	public override bool Holster( long steamId, string itemId )
	{
		var player = Find( steamId );
		var equipment = FindEquipment( player, itemId );
		if ( !equipment.IsValid() ) return true;
		return !equipment.CanDrop && Remove( player, equipment );
	}

	public override bool RemoveLoose( long steamId, string itemId )
	{
		var player = Find( steamId );
		var equipment = FindEquipment( player, itemId );
		return equipment.IsValid() && equipment.CanDrop && RemoveStored( player, equipment );
	}

	public override double SnapshotAge()
	{
		var config = Config.Current;
		return config == null || config.Game == null || !config.Game.SnapshotEnabled ? 0 : config.Game.SnapshotSaveInterval;
	}
}
