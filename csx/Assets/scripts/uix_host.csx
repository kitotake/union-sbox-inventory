using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Sandbox;

/// <summary>Inventaire chargé d'un joueur. N'existe que sur le serveur.</summary>
public class UixInventory
{
	public const int HandCount = 9;
	public const int PocketCount = 6;
	/// <summary>Limite commune aux mains et aux poches, en grammes.</summary>
	public const int MaxWeight = 20000;
	public long SteamId;
	public UixSave Save;
	public int Revision = 1;
	public bool Dirty;
	public bool Closing;
	public UixRateLimiter Limiter = new UixRateLimiter();

	/// <summary>Dernière demande traitée, et sa réponse, renvoyées avec la vue.</summary>
	public int Ack;
	public string Message;

	/// <summary>Sac au sol en cours de fouille.</summary>
	public UixBag Bag;
	/// <summary>Vendeur chez qui se trouve le joueur.</summary>
	public GameObject Shop;
	/// <summary>Un paiement attend la réponse de DXRP.</summary>
	public bool Buying;
	/// <summary>Argent montré la dernière fois, pour rafraîchir l'étal quand il change.</summary>
	public long ShownFunds;
	/// <summary>L'arme sortie était-elle tenue (et non à la ceinture) au dernier contrôle ?</summary>
	public bool InHand;

	public UixPackTier PackTier => UixPacks.Find( Save.PackTier ) ?? UixPacks.Find( UixPacks.Basic );

	public UixStack Drawn => Save.Drawn < 0 ? null : Save.Hands[Save.Drawn];

	/// <summary>null : zone inconnue, ou sac absent.</summary>
	public UixStack[] Slots( int area ) => area == UixArea.Hands ? Save.Hands : area == UixArea.Pocket ? Save.Pocket : area == UixArea.Pack ? Save.Pack
		: area == UixArea.Ground && Bag != null ? Bag.Slots : null;

	public List<UixStack> Everything()
	{
		var all = new List<UixStack>();
		foreach ( var slots in new[] { Save.Hands, Save.Pocket, Save.Pack } )
			if ( slots != null ) foreach ( var stack in slots ) if ( stack != null ) all.Add( stack );
		return all;
	}

	static UixStack[] CopyOf( UixStack[] slots ) => slots == null ? null : slots.Select( x => x == null ? null : x.Copy( x.Count ) ).ToArray();

	/// <summary>Copie des cases, à rendre avec Restore si la sauvegarde échoue.</summary>
	public UixBackup Backup() => new UixBackup
	{
		Hands = CopyOf( Save.Hands ), Pocket = CopyOf( Save.Pocket ), Pack = CopyOf( Save.Pack ), PackTier = Save.PackTier,
		Bag = Bag, Ground = Bag == null ? null : CopyOf( Bag.Slots )
	};

	public void Restore( UixBackup backup )
	{
		Save.Hands = backup.Hands;
		Save.Pocket = backup.Pocket;
		Save.Pack = backup.Pack;
		Save.PackTier = backup.PackTier;
		if ( backup.Bag != null ) backup.Bag.Slots = backup.Ground;
	}
}

public class UixBackup
{
	public UixStack[] Hands;
	public UixStack[] Pocket;
	public UixStack[] Pack;
	public string PackTier;
	public UixBag Bag;
	public UixStack[] Ground;
}

/// <summary>
/// Règles de l'inventaire, côté serveur uniquement.
/// Principe contre les doublons : l'arme reste dans sa case même quand elle est en main. Ce que tient
/// le joueur est une copie que DXRP ne peut ni jeter ni enregistrer ; la perdre ne crée ni ne détruit rien.
/// </summary>
public class UixHost
{
	readonly UixGame _game;
	readonly Dictionary<long, UixInventory> _loaded = new Dictionary<long, UixInventory>();
	readonly Dictionary<long, string> _failed = new Dictionary<long, string>();
	readonly Dictionary<long, double> _retry = new Dictionary<long, double>();
	readonly HashSet<long> _seen = new HashSet<long>();
	readonly long _previousAlive;
	double _nextAlive;

	/// <summary>Appelé quand la vue d'un joueur a changé.</summary>
	public Action<long> Changed;

	public UixHost( UixGame game )
	{
		_game = game;
		_previousAlive = UixStore.ReadAlive();
		_shop = UixStore.ReadShop();
		Chests = new UixChests( game );
		Bags = new UixGroundBags( game );
	}

	public readonly UixChests Chests;
	public readonly UixGroundBags Bags;

	public UixInventory Find( long steamId ) => _loaded.GetValueOrDefault( steamId );

	void Touch( UixInventory inventory )
	{
		inventory.Revision++;
		Changed?.Invoke( inventory.SteamId );
	}

	/// <summary>Qui porte quel sac, à montrer à tous les joueurs. Le contenu n'y figure pas.</summary>
	public string WornPacks() => string.Join( ";", _loaded.Values.Where( x => !x.Closing && x.Save.Pack != null ).OrderBy( x => x.SteamId )
		.Select( x => $"{x.SteamId}:{x.PackTier.Id}" ) );

	/// <summary>À appeler chaque seconde.</summary>
	public void Tick( double now )
	{
		if ( now >= _nextAlive )
		{
			_nextAlive = now + 10;
			UixStore.WriteAlive( DateTime.UtcNow.Ticks );
		}
		SyncSellers();
		Chests.Sync();
		Bags.Sync( now );
		var online = _game.Players();
		foreach ( var steamId in online ) EnsureLoaded( steamId, now );
		foreach ( var inventory in _loaded.Values.ToList() )
		{
			// Une fermeture dont l'écriture a échoué est retentée ; l'inventaire reste en mémoire entre-temps.
			if ( inventory.Closing ) { if ( online.Contains( inventory.SteamId ) ) inventory.Closing = false; else { Close( inventory.SteamId ); continue; } }
			Observe( inventory );
			CheckBag( inventory );
			if ( inventory.Shop != null && Funds( inventory ) != inventory.ShownFunds ) Changed?.Invoke( inventory.SteamId );
			if ( inventory.Dirty ) Persist( inventory );
		}
	}

	bool Persist( UixInventory inventory )
	{
		bool ok = UixStore.Write( inventory.SteamId, inventory.Save );
		inventory.Dirty = !ok;
		return ok;
	}

	void EnsureLoaded( long steamId, double now )
	{
		if ( steamId <= 0 || _loaded.ContainsKey( steamId ) ) return;
		if ( _retry.TryGetValue( steamId, out var at ) && now < at ) return;
		_retry[steamId] = now + 5;

		var result = UixStore.Load( steamId );
		if ( result.Status == UixLoad.Unreadable )
		{
			// Surtout ne pas créer d'inventaire vide : la sauvegarde existe, elle est seulement illisible.
			Fail( steamId, result.Message );
			return;
		}
		var save = result.Save;
		if ( result.Status == UixLoad.NotFound )
		{
			save = new UixSave
			{
				SteamId = steamId, Hands = new UixStack[UixInventory.HandCount],
				Pocket = new UixStack[UixInventory.PocketCount], Pack = new UixStack[UixPacks.Find( UixPacks.Basic ).Slots], PackTier = UixPacks.Basic
			};
			if ( !UixStore.Write( steamId, save ) )
			{
				Fail( steamId, "Impossible de créer la sauvegarde." );
				return;
			}
		}
		var inventory = new UixInventory { SteamId = steamId, Save = save };
		_loaded[steamId] = inventory;
		_failed.Remove( steamId );
		_retry.Remove( steamId );
		if ( _seen.Add( steamId ) ) RemoveSnapshotCopies( inventory );
		// La copie en main n'a pas survécu (redémarrage) : l'arme est simplement dans sa case.
		if ( inventory.Drawn == null || _game.ReadDrawn( steamId, inventory.Drawn.Id ) == null )
		{
			if ( save.Drawn != -1 ) { save.Drawn = -1; inventory.Dirty = true; }
		}
		Changed?.Invoke( steamId );
	}

	void Fail( long steamId, string message )
	{
		if ( !_failed.ContainsKey( steamId ) ) Log.Error( $"[Union csx] Inventaire de {steamId} non chargé : {message}" );
		_failed[steamId] = message;
		Changed?.Invoke( steamId );
	}

	/// <summary>
	/// DXRP recharge après un redémarrage les armes portées lors de son dernier instantané. Une arme rangée
	/// après cet instantané reviendrait donc des deux côtés : l'exemplaire rendu par DXRP est retiré.
	/// </summary>
	void RemoveSnapshotCopies( UixInventory inventory )
	{
		double age = _game.SnapshotAge();
		if ( age <= 0 || _previousAlive <= 0 ) return;
		long limit = _previousAlive - TimeSpan.FromSeconds( age + 60 ).Ticks;
		// Une arme passée ensuite dans un coffre ou un sac au sol reviendrait elle aussi des deux côtés.
		foreach ( var stack in inventory.Everything().Concat( Chests.StoredBy( inventory.SteamId ) ).Concat( Bags.StoredBy( inventory.SteamId ) ) )
		{
			if ( stack.StoredUtc < limit ) continue;
			if ( _game.RemoveLoose( inventory.SteamId, stack.Id ) )
				Log.Warning( $"[Union csx] Doublon d'instantané retiré à {inventory.SteamId} : {stack.Label}" );
		}
	}

	/// <summary>Recopie l'état de l'arme en main dans sa case, et constate sa disparition éventuelle.</summary>
	void Observe( UixInventory inventory )
	{
		var stack = inventory.Drawn;
		if ( stack == null ) return;
		var data = _game.ReadDrawn( inventory.SteamId, stack.Id );
		if ( data == null )
		{
			// Mort, changement de métier, arrestation : DXRP a retiré la copie.
			inventory.Save.Drawn = -1;
			inventory.Dirty = true;
			Touch( inventory );
		}
		else
		{
			inventory.InHand = _game.InHand( inventory.SteamId, stack.Id );
			if ( data == stack.Data ) return;
			stack.Data = data;
			inventory.Dirty = true;
		}
	}

	/// <summary>Départ définitif du joueur, avant que DXRP ne détruise son personnage.</summary>
	public void Close( long steamId )
	{
		_failed.Remove( steamId );
		_retry.Remove( steamId );
		var inventory = Find( steamId );
		if ( inventory == null ) return;
		Observe( inventory );
		inventory.Save.Drawn = -1;
		inventory.Bag = null;
		if ( Persist( inventory ) ) { _loaded.Remove( steamId ); Chests.Forget( steamId ); }
		else inventory.Closing = true;
	}

	/// <summary>Arrêt du serveur ou du script.</summary>
	public void SaveAll()
	{
		foreach ( var inventory in _loaded.Values.ToList() )
		{
			Observe( inventory );
			Persist( inventory );
		}
	}

	// Renvoie null si la demande doit être ignorée. Le joueur est toujours celui que le réseau a authentifié.
	UixInventory Begin( long steamId, int revision, double now )
	{
		var inventory = Find( steamId );
		if ( inventory == null || inventory.Closing || !inventory.Limiter.TryTake( now ) ) return null;
		if ( revision != inventory.Revision )
		{
			Changed?.Invoke( steamId );
			return null;
		}
		return _game.CanAct( steamId ) ? inventory : null;
	}

	bool Holster( UixInventory inventory )
	{
		var stack = inventory.Drawn;
		if ( stack == null ) return true;
		var data = _game.ReadDrawn( inventory.SteamId, stack.Id );
		if ( data != null ) stack.Data = data;
		if ( !_game.Holster( inventory.SteamId, stack.Id ) ) return false;
		inventory.Save.Drawn = -1;
		return true;
	}

	/// <summary>Touche 1 à 9 : sort l'arme de la case ; la même touche la range.</summary>
	public void EquipHand( long steamId, int index, int revision, double now )
	{
		if ( index < 0 || index >= UixInventory.HandCount ) return;
		var inventory = Begin( steamId, revision, now );
		if ( inventory == null ) return;
		Equip( inventory, index );
	}

	bool IsWeapon( UixStack stack ) => stack != null && _game.Describe( stack ).IsWeapon;

	void Equip( UixInventory inventory, int index )
	{
		long steamId = inventory.SteamId;
		int before = inventory.Save.Drawn;
		if ( before < 0 && !IsWeapon( inventory.Save.Hands[index] ) ) return;
		// Sortie mais plus en main (la roue d'outils a pris les mains) : sa touche la reprend.
		if ( index == before && !_game.InHand( steamId, inventory.Drawn.Id ) )
		{
			_game.TakeInHand( steamId, inventory.Drawn.Id );
			inventory.InHand = true;
			return;
		}
		if ( !Holster( inventory ) )
		{
			_game.Notify( steamId, "Impossible de ranger l'arme sortie.", false );
			return;
		}
		var stack = inventory.Save.Hands[index];
		if ( index != before && IsWeapon( stack ) )
		{
			if ( _game.Has( steamId, stack.Id ) ) _game.Notify( steamId, "Tu as déjà cette arme sur toi.", false );
			else if ( _game.Draw( steamId, stack.Id, stack.Data ) ) { inventory.Save.Drawn = index; inventory.InHand = true; }
			else _game.Notify( steamId, "Impossible de sortir cette arme.", false );
		}
		// Un échec d'écriture ne perd rien : l'arme est dans sa case avant comme après. L'écriture est retentée.
		Persist( inventory );
		Touch( inventory );
	}

	// --- Places et poids.

	int WeightOf( UixStack stack ) => stack == null ? 0 : _game.Describe( stack ).Weight * stack.Count;
	/// <summary>Zones soumises à une même limite de poids : mains et poches ensemble, sac porté, sac au sol.</summary>
	static int GroupOf( int area ) => area == UixArea.Hands ? UixArea.Pocket : area;
	static int MaxLoad( UixInventory inventory, int area ) => area == UixArea.Pack ? inventory.PackTier.MaxWeight
		: area == UixArea.Ground ? (inventory.Bag == null ? 0 : inventory.Bag.Tier.MaxWeight) : UixInventory.MaxWeight;
	int WeightOf( UixStack[] slots ) => slots == null ? 0 : slots.Sum( x => WeightOf( x ) );

	/// <summary>Charge soumise à la limite de cette zone : mains et poches se partagent la même.</summary>
	int Load( UixInventory inventory, int area ) => GroupOf( area ) == UixArea.Pocket
		? WeightOf( inventory.Save.Hands ) + WeightOf( inventory.Save.Pocket ) : WeightOf( inventory.Slots( area ) );

	const string Full = "Inventaire plein.";
	const string TooHeavy = "Poids maximal atteint.";
	const string NotSaved = "Sauvegarde impossible, rien n'a changé.";

	/// <summary>Range toute la pile dans la première zone qui l'accepte en entier. Renvoie null si c'est fait, sinon la raison.</summary>
	string AddAll( UixInventory inventory, UixStack stack, out int usedArea )
	{
		usedArea = -1;
		var item = _game.Describe( stack );
		var order = item.IsWeapon ? new[] { UixArea.Hands, UixArea.Pocket, UixArea.Pack } : new[] { UixArea.Pocket, UixArea.Pack, UixArea.Hands };
		var failure = Full;
		foreach ( var area in order )
		{
			var slots = inventory.Slots( area );
			if ( slots == null ) continue;
			if ( Load( inventory, area ) + WeightOf( stack ) > MaxLoad( inventory, area ) ) { failure = TooHeavy; continue; }
			int room = slots.Sum( x => x == null ? item.MaxStack : x.Matches( stack ) ? Math.Max( 0, item.MaxStack - x.Count ) : 0 );
			if ( room < stack.Count ) continue;
			int left = stack.Count;
			for ( int i = 0; i < slots.Length && left > 0; i++ )
			{
				if ( slots[i] == null || !slots[i].Matches( stack ) ) continue;
				int added = Math.Min( left, Math.Max( 0, item.MaxStack - slots[i].Count ) );
				slots[i].Count += added;
				left -= added;
			}
			for ( int i = 0; i < slots.Length && left > 0; i++ )
			{
				if ( slots[i] != null ) continue;
				int added = Math.Min( left, item.MaxStack );
				slots[i] = stack.Copy( added );
				left -= added;
			}
			usedArea = area;
			return null;
		}
		return failure;
	}

	/// <summary>Range l'arme DXRP tenue dans la première case libre : mains, puis poches, puis sac.</summary>
	public void StoreHeld( long steamId, int revision, double now )
	{
		var inventory = Begin( steamId, revision, now );
		if ( inventory == null ) return;
		var held = _game.Held( steamId );
		if ( held == null )
		{
			_game.Notify( steamId, "Rien à ranger.", false );
			return;
		}
		var backup = inventory.Backup();
		var stack = new UixStack { Id = held.Id, Label = held.Label, Data = held.Data, StoredUtc = DateTime.UtcNow.Ticks, StoredBy = steamId };
		var failure = AddAll( inventory, stack, out var area );
		if ( failure != null )
		{
			_game.Notify( steamId, failure, false );
			return;
		}
		// Sauvegarder d'abord : si l'écriture échoue, DXRP garde l'arme et rien n'a changé.
		if ( !Persist( inventory ) )
		{
			inventory.Restore( backup );
			_game.Notify( steamId, "Sauvegarde impossible, arme conservée.", false );
			return;
		}
		if ( !_game.RemoveHeld( steamId, held.Id ) )
		{
			inventory.Restore( backup );
			Persist( inventory );
			_game.Notify( steamId, "Impossible de ranger cette arme.", false );
			return;
		}
		_game.Notify( steamId, $"{held.Label} rangé dans {(area == UixArea.Hands ? "les mains" : area == UixArea.Pocket ? "les poches" : "le sac à dos")}.", true );
		Touch( inventory );
	}

	// --- Demandes de l'inventaire ouvert. Chacune reçoit une réponse, affichée dans le panneau.

	UixInventory BeginAction( long steamId, int request, int revision, double now )
	{
		var inventory = Find( steamId );
		if ( inventory == null || inventory.Closing || !inventory.Limiter.TryTake( now ) ) return null;
		inventory.Ack = request;
		CheckBag( inventory );
		if ( revision == inventory.Revision && _game.CanAct( steamId ) ) return inventory;
		Refuse( inventory, revision != inventory.Revision ? "L'inventaire a changé. Réessaie." : "Impossible pour le moment." );
		return null;
	}

	void Refuse( UixInventory inventory, string message )
	{
		inventory.Message = message;
		Changed?.Invoke( inventory.SteamId );
	}

	bool Commit( UixInventory inventory, UixBackup backup, string message ) => Commit( inventory, backup, message, false );

	/// <summary>Enregistre le changement, ou rend les cases telles qu'elles étaient. ground : le sac ou le coffre ouvert a changé aussi.</summary>
	bool Commit( UixInventory inventory, UixBackup backup, string message, bool ground )
	{
		return Finish( inventory, backup, SaveWith( inventory, ground ? inventory.Bag : null ), message );
	}

	bool Finish( UixInventory inventory, UixBackup backup, bool saved, string message )
	{
		if ( !saved ) inventory.Restore( backup );
		inventory.Message = saved ? message : NotSaved;
		Touch( inventory );
		return saved;
	}

	static bool IsSlot( UixStack[] slots, int index ) => slots != null && index >= 0 && index < slots.Length;

	// L'arme sortie est une copie : elle est rangée avant que sa case ne change de contenu.
	bool ReleaseSlot( UixInventory inventory, int area, int index ) =>
		area != UixArea.Hands || index != inventory.Save.Drawn || inventory.Save.Drawn < 0 || Holster( inventory );

	/// <summary>Déplace, divise, fusionne ou échange.</summary>
	public void Move( long steamId, int request, int revision, double now, int fromArea, int from, int toArea, int to, int count )
	{
		var inventory = BeginAction( steamId, request, revision, now );
		if ( inventory == null ) return;
		var source = inventory.Slots( fromArea );
		var target = inventory.Slots( toArea );
		if ( !IsSlot( source, from ) || !IsSlot( target, to ) || source[from] == null || count <= 0 || count > source[from].Count
			|| (fromArea == toArea && from == to) )
		{
			Refuse( inventory, "Action impossible." );
			return;
		}
		var item = _game.Describe( source[from] );
		if ( count < source[from].Count && !item.CanSplit ) { Refuse( inventory, "Cet objet ne se sépare pas." ); return; }
		bool across = GroupOf( fromArea ) != GroupOf( toArea );
		bool swap = target[to] != null && !target[to].Matches( source[from] );
		int moved = count;
		if ( swap )
		{
			if ( count != source[from].Count ) { Refuse( inventory, "Case occupée." ); return; }
			int diff = WeightOf( source[from] ) - WeightOf( target[to] );
			// Seul le côté qui s'alourdit est contrôlé.
			if ( across && ((diff > 0 && Load( inventory, toArea ) + diff > MaxLoad( inventory, toArea )) || (diff < 0 && Load( inventory, fromArea ) - diff > MaxLoad( inventory, fromArea ))) )
			{
				Refuse( inventory, TooHeavy );
				return;
			}
		}
		else
		{
			if ( target[to] != null ) moved = Math.Min( moved, item.MaxStack - target[to].Count );
			if ( moved <= 0 ) { Refuse( inventory, "Case pleine." ); return; }
			if ( across && item.Weight > 0 )
			{
				int room = Math.Max( 0, MaxLoad( inventory, toArea ) - Load( inventory, toArea ) ) / item.Weight;
				if ( room < moved && (room == 0 || !item.CanSplit) ) { Refuse( inventory, TooHeavy ); return; }
				moved = Math.Min( moved, room );
			}
		}
		if ( !ReleaseSlot( inventory, fromArea, from ) || !ReleaseSlot( inventory, toArea, to ) )
		{
			Refuse( inventory, "Impossible de ranger l'arme sortie." );
			return;
		}
		var backup = inventory.Backup();
		if ( swap )
		{
			var other = target[to];
			target[to] = source[from];
			source[from] = other;
		}
		else
		{
			if ( target[to] == null ) target[to] = source[from].Copy( moved );
			else target[to].Count += moved;
			source[from].Count -= moved;
			if ( source[from].Count == 0 ) source[from] = null;
		}
		bool ground = fromArea == UixArea.Ground || toArea == UixArea.Ground;
		if ( ground )
		{
			// Dans le coffre ou le sac, l'arme garde le nom de celui qui l'a rangée ; seul ce qui en sort change de porteur.
			if ( fromArea != UixArea.Ground ) Own( inventory, source[from], target[to] );
			else if ( toArea != UixArea.Ground ) Own( inventory, target[to], source[from] );
		}
		if ( Commit( inventory, backup, moved == count ? "Objet déplacé" : $"Déplacé en partie : {moved} sur {count}", ground ) && ground ) TouchOthers( inventory );
	}

	// --- Mort et sacs au sol.

	/// <summary>
	/// taken sort du coffre ou du sac vers ce joueur, left y entre. La date de rangement vise les armes que DXRP pourrait
	/// rendre à leur ancien porteur : elle ne suit pas un autre joueur.
	/// </summary>
	static void Own( UixInventory inventory, UixStack taken, UixStack left )
	{
		if ( taken != null && taken.StoredBy != inventory.SteamId ) taken.StoredUtc = taken.StoredBy = 0;
		// Arme rangée avant que le nom du porteur ne soit noté.
		if ( left != null && left.StoredUtc > 0 && left.StoredBy == 0 ) left.StoredBy = inventory.SteamId;
	}

	/// <summary>Les autres joueurs qui fouillent le même sac voient le changement, et leurs demandes en cours sont refusées.</summary>
	void TouchOthers( UixInventory inventory )
	{
		foreach ( var other in _loaded.Values )
			if ( other != inventory && other.Bag != null && other.Bag == inventory.Bag ) Touch( other );
	}

	/// <summary>Ferme le sac fouillé s'il a disparu ou si le joueur s'en est éloigné.</summary>
	void CheckBag( UixInventory inventory )
	{
		if ( inventory.Shop != null && (!SellerExists( inventory.Shop ) || !_game.CanAct( inventory.SteamId ) || !_game.CanReach( inventory.SteamId, inventory.Shop )) )
		{
			inventory.Shop = null;
			Touch( inventory );
		}
		var bag = inventory.Bag;
		if ( bag == null || (!bag.Gone && (bag.Chest == null || Chests.CanOpen( inventory.SteamId, bag.Chest )) && _game.CanAct( inventory.SteamId ) && _game.CanReach( inventory.SteamId, bag.Target )) ) return;
		inventory.Bag = null;
		Touch( inventory );
	}

	/// <summary>
	/// Mort du joueur, une fois ses armes retirées par DXRP. Son sac tombe toujours, avec son contenu ;
	/// l'arme qu'il tenait, selon la chance réglée. Le reste est gardé.
	/// </summary>
	public void Died( long steamId )
	{
		var inventory = Find( steamId );
		if ( inventory == null || inventory.Closing ) return;
		int hand = inventory.InHand ? inventory.Save.Drawn : -1;
		inventory.Save.Drawn = -1;
		inventory.InHand = false;
		inventory.Bag = null;
		inventory.Shop = null;
		inventory.Dirty = true;
		var backup = inventory.Backup();
		bool dropWeapon = hand >= 0 && _game.Roll() * 100.0 < _game.DeathDropChance();
		var bag = TakeOff( inventory, false );
		if ( !SaveWith( inventory, bag ) )
		{
			inventory.Restore( backup );
			Touch( inventory );
			return;
		}
		if ( bag != null ) Bags.Add( bag );
		// Enregistrée à part, après le sac : si cela échoue, l'arme reste simplement dans sa case.
		UixBag weapon = null;
		var place = dropWeapon ? _game.BagPlace( steamId, true ) ?? _game.BagPlace( steamId, false ) : null;
		if ( place != null )
		{
			backup = inventory.Backup();
			weapon = PutDown( inventory, inventory.Save.Hands, hand, place );
			if ( SaveWith( inventory, weapon ) ) Bags.Add( weapon );
			else { inventory.Restore( backup ); weapon = null; }
		}
		if ( bag != null || weapon != null )
			_game.Notify( steamId, $"Tombé au sol : {(bag == null ? "" : bag.Tier.Label)}{(bag != null && weapon != null ? ", " : "")}{(weapon == null ? "" : weapon.Slots[0].Label)}.", false );
		Touch( inventory );
	}

	/// <summary>Retire le sac du dos, prêt à être posé. null : pas de sac, ou pas de place ; rien n'a alors changé.</summary>
	UixBag TakeOff( UixInventory inventory, bool thrown )
	{
		if ( inventory.Save.Pack == null ) return null;
		var place = _game.BagPlace( inventory.SteamId, thrown );
		if ( place == null ) return null;
		var bag = UixGroundBags.New( inventory.SteamId, inventory.PackTier, inventory.Save.Pack, place );
		foreach ( var stack in bag.Slots ) Own( inventory, null, stack );
		inventory.Save.Pack = null;
		inventory.Save.PackTier = null;
		return bag;
	}

	/// <summary>Enregistre ensemble le joueur et le sac qu'il pose ou prend : un arrêt brutal ne peut ni le perdre ni le doubler.</summary>
	bool SaveWith( UixInventory inventory, UixBag bag )
	{
		if ( bag == null || bag.Key == null ) return Persist( inventory );
		bool saved = UixStore.WriteTransfer( inventory.SteamId, inventory.Save, bag.Key, bag.ToSave() );
		inventory.Dirty = !saved;
		return saved;
	}

	/// <summary>Jette le sac porté, avec son contenu. N'importe qui peut ensuite le fouiller ou le prendre.</summary>
	public void DropPack( long steamId, int request, int revision, double now )
	{
		var inventory = BeginAction( steamId, request, revision, now );
		if ( inventory == null ) return;
		if ( inventory.Save.Pack == null ) { Refuse( inventory, "Tu ne portes pas de sac à dos." ); return; }
		var backup = inventory.Backup();
		var bag = TakeOff( inventory, true );
		if ( bag == null ) { Refuse( inventory, "Aucune place libre pour poser ce sac." ); return; }
		if ( Finish( inventory, backup, SaveWith( inventory, bag ), $"{bag.Tier.Label} jeté" ) ) Bags.Add( bag );
	}

	/// <summary>Commence à fouiller un sac au sol.</summary>
	public void OpenBag( long steamId, UixBag bag, double now )
	{
		var inventory = Find( steamId );
		if ( inventory == null || inventory.Closing || !inventory.Limiter.TryTake( now ) || bag.Gone ) return;
		if ( !_game.CanAct( steamId ) || !_game.CanReach( steamId, bag.Target ) ) return;
		inventory.Bag = bag;
		inventory.Shop = null;
		Touch( inventory );
	}

	public void OpenChest( long steamId, GameObject target, double now )
	{
		var inventory = Find( steamId );
		if ( inventory == null || inventory.Closing || !inventory.Limiter.TryTake( now ) ) return;
		if ( !_game.CanAct( steamId ) || !_game.CanReach( steamId, target ) ) return;
		var chest = Chests.Open( steamId, target, out var refusal );
		if ( chest == null ) { _game.Notify( steamId, refusal, false ); return; }
		inventory.Bag = chest;
		inventory.Shop = null;
		Touch( inventory );
	}

	public void CloseBag( long steamId )
	{
		var inventory = Find( steamId );
		if ( inventory == null || (inventory.Bag == null && inventory.Shop == null) ) return;
		inventory.Bag = null;
		inventory.Shop = null;
		Touch( inventory );
	}

	/// <summary>Met sur son dos le sac fouillé, avec ce qu'il contient encore.</summary>
	public void TakeBag( long steamId, int request, int revision, double now )
	{
		var inventory = BeginAction( steamId, request, revision, now );
		if ( inventory == null ) return;
		var bag = inventory.Bag;
		if ( bag == null || bag.Chest != null || bag.Item ) { Refuse( inventory, "Action impossible." ); return; }
		if ( inventory.Save.Pack != null ) { Refuse( inventory, "Tu portes déjà un sac à dos." ); return; }
		var backup = inventory.Backup();
		foreach ( var stack in bag.Slots ) Own( inventory, stack, null );
		inventory.Save.Pack = bag.Slots;
		inventory.Save.PackTier = bag.Tier.Id;
		// Enregistré comme pris en même temps que le joueur : même si l'effacement est coupé, il ne reviendra pas.
		bag.Gone = true;
		if ( !SaveWith( inventory, bag ) )
		{
			bag.Gone = false;
			Finish( inventory, backup, false, null );
			return;
		}
		bag.Slots = new UixStack[bag.Tier.Slots];
		Bags.Forget( bag );
		Finish( inventory, backup, true, $"{bag.Tier.Label} ramassé" );
		foreach ( var other in _loaded.Values.ToList() ) CheckBag( other );
	}

	void TakeFromBag( UixInventory inventory, int index )
	{
		var backup = inventory.Backup();
		var stack = inventory.Bag.Slots[index];
		inventory.Bag.Slots[index] = null;
		Own( inventory, stack, null );
		var failure = AddAll( inventory, stack, out _ );
		if ( failure != null )
		{
			inventory.Restore( backup );
			Refuse( inventory, failure );
			return;
		}
		if ( Commit( inventory, backup, $"{stack.Label} pris", true ) ) TouchOthers( inventory );
	}

	/// <summary>Équipe un sac. Celui qui était porté prend la place de l'objet utilisé, et son contenu suit.</summary>
	void WearPack( UixInventory inventory, UixStack[] slots, int index, UixPackTier tier )
	{
		var old = inventory.Save.Pack == null ? null : inventory.PackTier;
		if ( old != null && old.Id == tier.Id ) { Refuse( inventory, "Tu portes déjà ce sac à dos." ); return; }
		var backup = inventory.Backup();
		slots[index] = old == null ? null : new UixStack { Id = old.ItemId, Label = old.Label };
		var pack = new UixStack[tier.Slots];
		if ( old != null )
		{
			var content = inventory.Save.Pack;
			if ( content.Count( x => x != null ) > tier.Slots || WeightOf( content ) > tier.MaxWeight )
			{
				inventory.Restore( backup );
				Refuse( inventory, "Ce sac est trop petit pour tout ce que tu portes." );
				return;
			}
			for ( int i = 0; i < content.Length; i++ ) if ( i < pack.Length ) pack[i] = content[i];
			for ( int i = pack.Length; i < content.Length; i++ )
				if ( content[i] != null ) pack[Array.IndexOf( pack, null )] = content[i];
		}
		inventory.Save.Pack = pack;
		inventory.Save.PackTier = tier.Id;
		Commit( inventory, backup, $"{tier.Label} équipé" );
	}

	static UixBag PutDown( UixInventory inventory, UixStack[] slots, int index, UixSellerSpot place )
	{
		var stack = slots[index];
		slots[index] = null;
		Own( inventory, null, stack );
		return UixGroundBags.NewItem( inventory.SteamId, stack, place );
	}

	/// <summary>Jette toute la pile au sol.</summary>
	public void Drop( long steamId, int request, int revision, double now, int area, int index )
	{
		var inventory = BeginAction( steamId, request, revision, now );
		if ( inventory == null ) return;
		var slots = inventory.Slots( area );
		if ( area == UixArea.Ground || !IsSlot( slots, index ) || slots[index] == null ) { Refuse( inventory, "Action impossible." ); return; }
		var place = _game.BagPlace( steamId, true );
		if ( place == null ) { Refuse( inventory, "Aucune place libre pour poser cet objet." ); return; }
		if ( !ReleaseSlot( inventory, area, index ) ) { Refuse( inventory, "Impossible de ranger l'arme sortie." ); return; }
		var backup = inventory.Backup();
		var item = PutDown( inventory, slots, index, place );
		if ( Finish( inventory, backup, SaveWith( inventory, item ), "Objet jeté" ) ) Bags.Add( item );
	}

	public void Use( long steamId, int request, int revision, double now, int area, int index )
	{
		var inventory = BeginAction( steamId, request, revision, now );
		if ( inventory == null ) return;
		var slots = inventory.Slots( area );
		if ( !IsSlot( slots, index ) || slots[index] == null ) { Refuse( inventory, "Action impossible." ); return; }
		if ( area == UixArea.Ground ) { TakeFromBag( inventory, index ); return; }
		var item = _game.Describe( slots[index] );
		if ( item.IsWeapon )
		{
			inventory.Message = null;
			if ( area == UixArea.Hands ) { Equip( inventory, index ); Refuse( inventory, null ); }
			else Refuse( inventory, "Glisse cette arme dans une case de main pour la sortir." );
			return;
		}
		if ( !item.Usable ) { Refuse( inventory, "Impossible d'utiliser cet objet." ); return; }
		if ( item.EquipsPack ) { WearPack( inventory, slots, index, UixPacks.Find( item.PackTier ) ); return; }
		if ( !item.ConsumeOnUse ) { Refuse( inventory, $"{item.Label} : utilisé" ); return; }
		var backup = inventory.Backup();
		slots[index].Count--;
		if ( slots[index].Count == 0 ) slots[index] = null;
		Commit( inventory, backup, $"{item.Label} : utilisé" );
	}

	// --- Vendeurs. shop.json illisible : _shop est null, rien ne se vend et rien n'est écrit par-dessus.

	readonly UixShopFile _shop;
	readonly Dictionary<string, GameObject> _sellers = new Dictionary<string, GameObject>();
	/// <summary>Vendeurs dont la création a échoué : pas de nouvel essai chaque seconde.</summary>
	readonly HashSet<string> _badSellers = new HashSet<string>();
	const int MaxPrice = 10000000;
	const int MaxPerBuy = 10;
	const int MaxSellers = 50;

	static bool SellerExists( GameObject seller ) => seller.IsValid();

	List<UixSellerSpot> SellersHere()
	{
		var map = _game.MapName();
		return _shop == null ? new List<UixSellerSpot>() : _shop.Sellers.Where( x => x.Map == map ).ToList();
	}

	/// <summary>Recrée les vendeurs manquants de la carte, et retire ceux qui n'y sont plus.</summary>
	void SyncSellers()
	{
		var here = SellersHere();
		foreach ( var id in _sellers.Keys.ToList() )
		{
			if ( here.Any( x => x.Id == id ) && _sellers[id].IsValid() ) continue;
			if ( _sellers[id].IsValid() ) _sellers[id].Destroy();
			_sellers.Remove( id );
		}
		foreach ( var spot in here )
		{
			if ( _sellers.ContainsKey( spot.Id ) || _badSellers.Contains( spot.Id ) ) continue;
			var seller = _game.SpawnSeller( spot );
			if ( seller.IsValid() ) _sellers[spot.Id] = seller;
			else _badSellers.Add( spot.Id );
		}
	}

	public void RemoveSellers()
	{
		Chests.RemoveAll();
		foreach ( var seller in _sellers.Values ) if ( seller.IsValid() ) seller.Destroy();
		_sellers.Clear();
	}

	/// <summary>0 : pas en vente. -1 : ne peut pas l'être.</summary>
	int PriceOf( UixItem item )
	{
		if ( item.Price < 0 ) return -1;
		if ( _shop == null ) return 0;
		return _shop.Prices.TryGetValue( item.Id, out var price ) ? Math.Clamp( price, 0, MaxPrice ) : item.Price;
	}

	static int MaxFor( UixItem item ) => Math.Min( item.MaxStack, MaxPerBuy );

	static long Money( UixInventory inventory, string id ) => inventory.Everything().Where( x => x.Id == id ).Sum( x => (long)x.Count );
	static long Bills( UixInventory inventory ) => Money( inventory, "cash" );

	/// <summary>Le joueur est-il devant un marché noir ?</summary>
	bool AtBlackMarket( UixInventory inventory )
	{
		foreach ( var spot in SellersHere() )
			if ( spot.Black && _sellers.TryGetValue( spot.Id, out var seller ) && seller == inventory.Shop ) return true;
		return false;
	}

	long Funds( UixInventory inventory ) => Bills( inventory ) + _game.Wallet( inventory.SteamId ) + _game.Bank( inventory.SteamId );

	UixShopView ShowShop( UixInventory inventory )
	{
		inventory.ShownFunds = Funds( inventory );
		bool black = AtBlackMarket( inventory );
		var view = new UixShopView
		{
			Cash = Bills( inventory ) + _game.Wallet( inventory.SteamId ), Bank = _game.Bank( inventory.SteamId ),
			Black = black, Dirty = black ? Money( inventory, "dirty_money" ) : 0
		};
		foreach ( var item in _game.Catalog.Items )
			if ( PriceOf( item ) > 0 && item.BlackMarket == black ) view.Offers.Add( new UixOffer { Item = Show( item, 1 ), Price = PriceOf( item ), Max = MaxFor( item ) } );
		return view;
	}

	public void OpenShop( long steamId, GameObject seller, double now )
	{
		var inventory = Find( steamId );
		if ( inventory == null || inventory.Closing || !inventory.Limiter.TryTake( now ) || !_sellers.ContainsValue( seller ) ) return;
		if ( !_game.CanAct( steamId ) || !_game.CanReach( steamId, seller ) ) return;
		if ( _shop == null || !_game.EconomyOpen() )
		{
			_game.Notify( steamId, "Le vendeur est fermé pour le moment.", false );
			return;
		}
		inventory.Bag = null;
		inventory.Shop = seller;
		Touch( inventory );
	}

	/// <summary>Retire les billets et range l'achat. Renvoie null si c'est fait, sinon la raison : l'appelant rend alors les cases.</summary>
	string Hand( UixInventory inventory, UixItem item, int count, int bills, string money )
	{
		foreach ( var slots in new[] { inventory.Save.Hands, inventory.Save.Pocket, inventory.Save.Pack } )
		{
			if ( slots == null ) continue;
			for ( int i = 0; i < slots.Length && bills > 0; i++ )
			{
				if ( slots[i] == null || slots[i].Id != money ) continue;
				int taken = Math.Min( bills, slots[i].Count );
				bills -= taken;
				slots[i].Count -= taken;
				if ( slots[i].Count == 0 ) slots[i] = null;
			}
		}
		if ( bills > 0 ) return "Tu n'as plus assez de liquide.";
		if ( item.EquipsPack && inventory.Save.Pack == null )
		{
			var tier = UixPacks.Find( item.PackTier );
			inventory.Save.Pack = new UixStack[tier.Slots];
			inventory.Save.PackTier = tier.Id;
			return null;
		}
		return AddAll( inventory, new UixStack { Id = item.Id, Label = item.Label, Count = count }, out _ );
	}

	/// <summary>
	/// Achat. Le paiement DXRP se termine plus tard : la place est vérifiée avant, puis l'objet n'est remis
	/// qu'une fois l'argent débité. S'il ne peut plus l'être, l'argent est rendu.
	/// </summary>
	public Task Buy( long steamId, int request, int revision, double now, string itemId, int count, int seenPrice, bool card ) =>
		Pay( steamId, request, revision, now, itemId, count, seenPrice, card, false );

	/// <summary>Achat payé en entier avec l'objet « argent sale ». Seulement au marché noir.</summary>
	public Task BuyDirty( long steamId, int request, int revision, double now, string itemId, int count, int seenPrice ) =>
		Pay( steamId, request, revision, now, itemId, count, seenPrice, false, true );

	async Task Pay( long steamId, int request, int revision, double now, string itemId, int count, int seenPrice, bool card, bool dirty )
	{
		var known = Find( steamId );
		int before = known == null ? 0 : known.Ack;
		var inventory = BeginAction( steamId, request, revision, now );
		if ( inventory == null ) return;
		var item = _game.Catalog.Find( itemId );
		if ( inventory.Shop == null || item == null || PriceOf( item ) <= 0 || count < 1 || count > MaxFor( item ) ) { Refuse( inventory, "Achat impossible." ); return; }
		bool black = AtBlackMarket( inventory );
		if ( item.BlackMarket != black || (dirty && !black) ) { Refuse( inventory, "Achat impossible." ); return; }
		if ( card && black ) { Refuse( inventory, "Le marché noir ne prend pas la carte." ); return; }
		if ( inventory.Buying ) { Refuse( inventory, "Un paiement est déjà en cours." ); return; }
		if ( !_game.EconomyOpen() ) { Refuse( inventory, "Le vendeur est fermé pour le moment." ); return; }
		int price = PriceOf( item );
		if ( price != seenPrice ) { Refuse( inventory, "Le prix a changé. Vérifie-le avant d'acheter." ); return; }
		int total = price * count;
		var money = dirty ? "dirty_money" : "cash";
		if ( dirty && Money( inventory, money ) < total ) { Refuse( inventory, "Pas assez d'argent sale." ); return; }
		int bills = card ? 0 : (int)Math.Min( total, Money( inventory, money ) );
		int due = total - bills;
		if ( due > (card ? _game.Bank( steamId ) : _game.Wallet( steamId )) ) { Refuse( inventory, card ? "Pas assez d'argent en banque." : "Pas assez de liquide." ); return; }

		var backup = inventory.Backup();
		var failure = Hand( inventory, item, count, bills, money );
		inventory.Restore( backup );
		if ( failure != null ) { Refuse( inventory, failure ); return; }

		var reason = $"Achat : {count} {item.Label}";
		if ( due > 0 )
		{
			// La réponse n'est donnée qu'après le paiement : d'ici là, la demande reste en attente côté joueur.
			inventory.Ack = before;
			inventory.Buying = true;
			int paid = await UixTasks.Try( () => _game.Charge( steamId, due, reason, card ) );
			inventory.Buying = false;
			inventory.Ack = request;
			if ( paid < 1 )
			{
				if ( paid < 0 ) Log.Error( $"[Union csx] Achat de {steamId} sans réponse de paiement : {due} $ peut-être débités, {count} {item.Id} non remis." );
				Refuse( inventory, "Paiement refusé." );
				return;
			}
		}
		bool here = Find( steamId ) == inventory && !inventory.Closing;
		if ( here )
		{
			backup = inventory.Backup();
			bool worn = item.EquipsPack && inventory.Save.Pack == null;
			failure = Hand( inventory, item, count, bills, money );
			if ( failure != null ) inventory.Restore( backup );
			else if ( Commit( inventory, backup, $"Acheté{(worn ? " et équipé" : "")} : {(count > 1 ? count + " x " : "")}{item.Label}" ) )
			{
				Log.Info( $"[Union csx] {steamId} a acheté {count} {item.Id} pour {total} $ ({(card ? "banque" : dirty ? "argent sale" : "liquide")})" );
				return;
			}
			else failure = NotSaved;
		}
		int returned = due == 0 ? 1 : await UixTasks.Try( () => _game.Credit( steamId, due, "Remboursement : " + reason, card ) );
		if ( returned < 1 ) Log.Error( $"[Union csx] Remboursement de {due} $ à {steamId} non confirmé ({reason})." );
		if ( here ) Refuse( inventory, returned < 1 ? "Achat annulé. Remboursement non confirmé : préviens un administrateur." : failure );
	}

	/// <summary>Change le prix d'un objet, depuis F7. 0 le retire de la vente.</summary>
	public UixAdminView AdminSetPrice( long steamId, bool isHost, string itemId, int price )
	{
		var view = AdminView( steamId, isHost );
		if ( !view.Allowed ) return view;
		var item = _game.Catalog.Find( itemId );
		if ( _shop == null || item == null || item.Price < 0 || price < 0 || price > MaxPrice ) { view.Notice = "Prix refusé."; return view; }
		bool had = _shop.Prices.TryGetValue( itemId, out var previous );
		_shop.Prices[itemId] = price;
		if ( !UixStore.WriteShop( _shop ) )
		{
			if ( had ) _shop.Prices[itemId] = previous;
			else _shop.Prices.Remove( itemId );
			view.Notice = "Prix non enregistré.";
			return view;
		}
		Log.Info( $"[Union csx] {steamId} a mis {item.Id} à {price} $" );
		foreach ( var inventory in _loaded.Values.ToList() ) if ( inventory.Shop != null ) Changed?.Invoke( inventory.SteamId );
		view = AdminView( steamId, isHost );
		view.Notice = price == 0 ? $"{item.Label} n'est plus en vente" : $"{item.Label} : {price} $";
		return view;
	}

	/// <summary>Place un vendeur devant l'administrateur, ou y déplace celui dont l'identifiant est donné.</summary>
	public UixAdminView AdminPlaceSeller( long steamId, bool isHost, string id ) => PlaceSeller( steamId, isHost, id, false );

	/// <summary>Place un nouveau marché noir. Il se déplace et se retire ensuite comme un vendeur.</summary>
	public UixAdminView AdminPlaceBlackMarket( long steamId, bool isHost ) => PlaceSeller( steamId, isHost, "", true );

	UixAdminView PlaceSeller( long steamId, bool isHost, string id, bool black )
	{
		var view = AdminView( steamId, isHost );
		if ( !view.Allowed ) return view;
		var old = string.IsNullOrEmpty( id ) ? null : SellersHere().FirstOrDefault( x => x.Id == id );
		if ( _shop == null || (old == null && (!string.IsNullOrEmpty( id ) || _shop.Sellers.Count >= MaxSellers)) ) { view.Notice = "Vendeur impossible à placer."; return view; }
		var spot = _game.PlaceAhead( steamId );
		if ( spot == null ) { view.Notice = "Pas de place devant toi."; return view; }
		spot.Black = old == null ? black : old.Black;
		// Un vendeur déplacé reçoit un nouvel identifiant : l'ancien personnage est retiré, un autre est créé.
		if ( old != null ) _shop.Sellers.Remove( old );
		_shop.Sellers.Add( spot );
		if ( !UixStore.WriteShop( _shop ) )
		{
			_shop.Sellers.Remove( spot );
			if ( old != null ) _shop.Sellers.Add( old );
			view.Notice = "Vendeur non enregistré.";
			return view;
		}
		Log.Info( $"[Union csx] {steamId} a {(old == null ? "placé" : "déplacé")} un {(spot.Black ? "marché noir" : "vendeur")} sur {spot.Map}" );
		SyncSellers();
		view = AdminView( steamId, isHost );
		view.Notice = _badSellers.Contains( spot.Id ) ? "Vendeur enregistré, mais il n'a pas pu apparaître." : (spot.Black ? "Marché noir " : "Vendeur ") + (old == null ? "placé" : "déplacé");
		return view;
	}

	/// <summary>Durée et conservation des sacs (items faux) ou des objets seuls (items vrai) au sol.</summary>
	public UixAdminView AdminSetGround( long steamId, bool isHost, bool items, int minutes, bool keep )
	{
		var view = AdminView( steamId, isHost );
		if ( !view.Allowed ) return view;
		if ( !UixGroundFile.IsValid( minutes ) ) { view.Notice = $"Durée refusée : de 1 à {UixGroundFile.MaxMinutes} minutes."; return view; }
		if ( !Bags.Set( items, minutes, keep ) ) { view.Notice = "Réglage non enregistré."; return view; }
		var what = items ? "Objets au sol" : "Sacs au sol";
		Log.Info( $"[Union csx] {steamId} : {what}, {minutes} min, {(keep ? "gardés" : "perdus")} au redémarrage" );
		view = AdminView( steamId, isHost );
		view.Notice = $"{what} : {minutes} min, {(keep ? "gardés" : "perdus")} au redémarrage";
		return view;
	}

	/// <summary>Coffres : id vide pour en placer un, sinon le mettre devant soi.</summary>
	public UixAdminView AdminPlaceChest( long steamId, bool isHost, string id )
	{
		var view = AdminView( steamId, isHost );
		return view.Allowed ? AfterChest( steamId, isHost, Chests.Put( steamId, id ), id ) : view;
	}

	public UixAdminView AdminRemoveChest( long steamId, bool isHost, string id )
	{
		var view = AdminView( steamId, isHost );
		return view.Allowed ? AfterChest( steamId, isHost, Chests.Remove( id ), id ) : view;
	}

	public UixAdminView AdminSetChest( long steamId, bool isHost, string id, int access, string jobId )
	{
		var view = AdminView( steamId, isHost );
		return view.Allowed ? AfterChest( steamId, isHost, Chests.SetAccess( id, access, jobId ), id ) : view;
	}

	UixAdminView AfterChest( long steamId, bool isHost, string result, string id )
	{
		Log.Info( $"[Union csx] {steamId}, coffre {(string.IsNullOrEmpty( id ) ? "nouveau" : id)} : {result}" );
		foreach ( var inventory in _loaded.Values.ToList() ) CheckBag( inventory );
		var view = AdminView( steamId, isHost );
		view.Notice = result;
		return view;
	}

	public UixAdminView AdminRemoveSeller( long steamId, bool isHost, string id )
	{
		var view = AdminView( steamId, isHost );
		if ( !view.Allowed ) return view;
		var old = SellersHere().FirstOrDefault( x => x.Id == id );
		if ( old == null ) { view.Notice = "Ce vendeur n'existe plus."; return view; }
		_shop.Sellers.Remove( old );
		if ( !UixStore.WriteShop( _shop ) ) { _shop.Sellers.Add( old ); view.Notice = "Vendeur non retiré."; return view; }
		Log.Info( $"[Union csx] {steamId} a retiré un vendeur de {old.Map}" );
		SyncSellers();
		view = AdminView( steamId, isHost );
		view.Notice = "Vendeur retiré";
		return view;
	}

	public bool CanReach( long steamId, GameObject target ) => _game.CanReach( steamId, target );

	/// <summary>Objet ramassé au sol. true : enregistré, l'appelant le retire du monde.</summary>
	public bool PickUp( long steamId, UixStack stack, long droppedBy, double now )
	{
		var inventory = Find( steamId );
		if ( inventory == null || inventory.Closing || !inventory.Limiter.TryTake( now ) || !_game.CanAct( steamId ) ) return false;
		var backup = inventory.Backup();
		var taken = stack.Copy( stack.Count );
		// Cette date vise les armes que DXRP pourrait rendre à leur ancien porteur, pas à un autre joueur.
		if ( droppedBy != steamId ) taken.StoredUtc = 0;
		var failure = AddAll( inventory, taken, out _ );
		if ( failure != null ) { _game.Notify( steamId, failure, false ); return false; }
		if ( !Commit( inventory, backup, null ) ) { _game.Notify( steamId, NotSaved, false ); return false; }
		_game.Notify( steamId, $"{stack.Label} ramassé.", true );
		return true;
	}

	/// <summary>
	/// Pour les autres modules : retire tous ces objets et en donne un autre, en une seule sauvegarde. Tout ou rien.
	/// commit faux : essai à blanc, place et poids compris, qui ne change rien. null : possible, ou fait. Sinon, la raison.
	/// </summary>
	public string Exchange( long steamId, List<UixStack> take, UixStack give, bool commit )
	{
		var inventory = Find( steamId );
		if ( inventory == null || inventory.Closing ) return "Ton inventaire n'est pas prêt.";
		if ( !_game.CanAct( steamId ) ) return "Impossible pour le moment.";
		var made = give == null ? null : _game.Catalog.Find( give.Id );
		if ( made == null || give.Count <= 0 || take == null || take.Any( x => x == null || x.Count <= 0 ) ) return "Échange impossible.";
		var backup = inventory.Backup();
		string failure = null;
		foreach ( var wanted in take )
		{
			var item = _game.Catalog.Find( wanted.Id );
			// Une arme garde son état et son numéro : elle ne se consomme pas ici.
			if ( item == null ) failure = "Échange impossible.";
			else if ( !Remove( inventory, wanted.Id, wanted.Count ) ) failure = $"Il te manque : {item.Label}.";
			if ( failure != null ) break;
		}
		if ( failure == null ) failure = AddAll( inventory, new UixStack { Id = made.Id, Label = made.Label, Count = give.Count }, out _ );
		if ( failure == null && commit && !Persist( inventory ) ) failure = NotSaved;
		if ( failure != null || !commit )
		{
			inventory.Restore( backup );
			return failure;
		}
		Touch( inventory );
		return null;
	}

	/// <summary>Retire des poches, puis du sac, puis des mains. false : il n'y en a pas assez, l'appelant rend les cases.</summary>
	static bool Remove( UixInventory inventory, string id, int count )
	{
		foreach ( var slots in new[] { inventory.Save.Pocket, inventory.Save.Pack, inventory.Save.Hands } )
		{
			if ( slots == null ) continue;
			for ( int i = 0; i < slots.Length && count > 0; i++ )
			{
				if ( slots[i] == null || slots[i].Id != id ) continue;
				int taken = Math.Min( count, slots[i].Count );
				slots[i].Count -= taken;
				count -= taken;
				if ( slots[i].Count == 0 ) slots[i] = null;
			}
		}
		return count == 0;
	}

	/// <summary>Objet posé au sol par un joueur. Enregistré comme pris en même temps que le joueur qui le reçoit.</summary>
	public bool PickUpItem( long steamId, UixBag item, double now )
	{
		var inventory = Find( steamId );
		if ( item.Gone || inventory == null || inventory.Closing || !inventory.Limiter.TryTake( now ) || !_game.CanAct( steamId ) ) return false;
		var backup = inventory.Backup();
		var stack = item.Slots[0];
		var taken = stack.Copy( stack.Count );
		Own( inventory, taken, null );
		var failure = AddAll( inventory, taken, out _ );
		if ( failure != null ) { _game.Notify( steamId, failure, false ); return false; }
		item.Gone = true;
		if ( !Finish( inventory, backup, SaveWith( inventory, item ), null ) )
		{
			item.Gone = false;
			_game.Notify( steamId, NotSaved, false );
			return false;
		}
		Bags.Forget( item );
		_game.Notify( steamId, $"{stack.Label} ramassé.", true );
		return true;
	}

	UixSlot[] Show( UixStack[] slots )
	{
		if ( slots == null ) return null;
		var shown = new UixSlot[slots.Length];
		for ( int i = 0; i < slots.Length; i++ )
		{
			if ( slots[i] == null ) continue;
			shown[i] = Show( _game.Describe( slots[i] ), slots[i].Count );
		}
		return shown;
	}

	UixSlot Show( UixItem item, int count )
	{
		var info = _game.InfoOf( item );
		return new UixSlot
		{
			Id = item.Id, Label = item.Label, Description = item.Description, Icon = item.Icon, Category = item.Category,
			Count = count, MaxStack = item.MaxStack, Weight = item.Weight, Usable = item.Usable, CanSplit = item.CanSplit,
			Rarity = info.Rarity, Illegal = info.Illegal
		};
	}

	public UixView View( long steamId )
	{
		var inventory = Find( steamId );
		if ( inventory == null )
			return new UixView { Ready = false, Notice = _failed.ContainsKey( steamId ) ? "Sauvegarde illisible : préviens un administrateur." : "Chargement..." };
		return new UixView
		{
			Ready = true, Revision = inventory.Revision, Drawn = inventory.Save.Drawn,
			Hands = Show( inventory.Save.Hands ), Pocket = Show( inventory.Save.Pocket ), Pack = Show( inventory.Save.Pack ),
			Weight = Load( inventory, UixArea.Hands ), MaxWeight = UixInventory.MaxWeight,
			PackWeight = Load( inventory, UixArea.Pack ), PackMaxWeight = inventory.PackTier.MaxWeight, PackLabel = inventory.PackTier.Label,
			Ground = inventory.Bag == null ? null : Show( inventory.Bag.Slots ), GroundLabel = inventory.Bag == null ? null : inventory.Bag.Tier.Label,
			GroundIsChest = inventory.Bag != null && inventory.Bag.Chest != null,
			GroundWeight = Load( inventory, UixArea.Ground ), GroundMaxWeight = MaxLoad( inventory, UixArea.Ground ),
			Shop = inventory.Shop == null ? null : ShowShop( inventory ),
			Ack = inventory.Ack, Message = inventory.Message
		};
	}

	/// <summary>Donne un objet Union à un joueur, depuis le panel F7. Mêmes droits que l'ouverture du panel.</summary>
	public UixAdminView AdminGive( long steamId, bool isHost, long target, string itemId )
	{
		var view = AdminView( steamId, isHost );
		if ( !view.Allowed ) return view;
		var item = _game.Catalog.Find( itemId );
		var inventory = Find( target );
		if ( item == null || inventory == null || inventory.Closing ) { view.Notice = "Don impossible : inventaire indisponible."; return view; }
		var backup = inventory.Backup();
		var failure = AddAll( inventory, new UixStack { Id = item.Id, Label = item.Label }, out _ );
		if ( failure == null && !Commit( inventory, backup, null ) ) failure = NotSaved;
		if ( failure == null )
		{
			Log.Info( $"[Union csx] {steamId} a donné 1 {item.Id} à {target}" );
			view = AdminView( steamId, isHost );
		}
		view.Notice = failure ?? $"1 {item.Label} donné à {_game.NameOf( target )}";
		return view;
	}

	/// <summary>Règle la rareté et la légalité d'un objet, depuis le panel F7.</summary>
	public UixAdminView AdminSetInfo( long steamId, bool isHost, string itemId, int rarity, bool illegal )
	{
		var view = AdminView( steamId, isHost );
		if ( !view.Allowed ) return view;
		var item = view.Items.FirstOrDefault( x => x.Id == itemId );
		if ( item == null || rarity < 0 || rarity >= UixRarity.Count ) { view.Notice = "Réglage impossible."; return view; }
		if ( !_game.SetInfo( itemId, new UixInfo { Rarity = rarity, Illegal = illegal } ) ) { view.Notice = "Réglage non enregistré."; return view; }
		Log.Info( $"[Union csx] {steamId} a réglé {item.Label} : {UixRarity.Name( rarity )}, {(illegal ? "illégal" : "légal")}" );
		item.Rarity = rarity;
		item.Illegal = illegal;
		view.Notice = $"{item.Label} : {UixRarity.Name( rarity )}, {(illegal ? "illégal" : "légal")}";
		foreach ( var id in _loaded.Keys.ToList() ) Changed?.Invoke( id );
		return view;
	}

	/// <summary>Droits revérifiés à chaque demande. isHost : l'hôte d'une partie locale ; jamais vrai pour un joueur de serveur dédié.</summary>
	public UixAdminView AdminView( long steamId, bool isHost )
	{
		bool allowed = isHost;
		try { allowed = allowed || _game.HasPermission( steamId, UixStore.AdminPermission() ); }
		catch ( Exception e ) { Log.Error( $"[Union csx] Vérification de permission en erreur, accès refusé : {e.Message}" ); }
		if ( !allowed )
		{
			Log.Warning( $"[Union csx] Panel administrateur refusé à {steamId}" );
			return new UixAdminView { Allowed = false, Notice = "Accès refusé : permission de rang requise." };
		}
		var view = new UixAdminView { Allowed = true };
		foreach ( var id in _game.Players() )
		{
			var inventory = Find( id );
			view.Players.Add( new UixAdminPlayer
			{
				SteamId = id, Name = _game.NameOf( id ),
				State = inventory != null ? (inventory.Dirty ? "à sauvegarder" : "sauvegardé") : _failed.ContainsKey( id ) ? "SAUVEGARDE ILLISIBLE" : "chargement",
				Used = inventory == null ? 0 : inventory.Everything().Count,
				Total = inventory == null ? 0 : UixInventory.HandCount + UixInventory.PocketCount + (inventory.Save.Pack == null ? 0 : inventory.Save.Pack.Length),
				Drawn = inventory == null || inventory.Drawn == null ? "" : inventory.Drawn.Label
			} );
		}
		foreach ( var item in _game.AllItems() )
		{
			var info = _game.InfoOf( item );
			view.Items.Add( new UixAdminItem { Id = item.Id, Label = item.Label, Rarity = info.Rarity, Illegal = info.Illegal, Price = PriceOf( item ) } );
		}
		foreach ( var spot in SellersHere() )
			view.Sellers.Add( new UixAdminSeller { Id = spot.Id, Black = spot.Black, Distance = $"à {_game.DistanceTo( steamId, spot ) * 0.0254f:0} m de toi" } );
		foreach ( var spot in Chests.Here() )
			view.Chests.Add( new UixAdminChest
			{
				Id = spot.Id, Label = Chests.LabelOf( spot ), Access = spot.Access, JobIds = spot.JobIds, Removed = spot.Removed,
				Distance = spot.Removed ? "retiré" : $"à {_game.DistanceTo( steamId, spot.Place ) * 0.0254f:0} m de toi"
			} );
		view.Ground = Bags.Settings;
		view.GroundBags = Bags.CountHere( false );
		view.GroundItems = Bags.CountHere( true );
		view.Jobs = _game.Jobs();
		view.Notice = $"{view.Players.Count} joueur(s)";
		return view;
	}
}
