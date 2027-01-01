using System;
using System.Linq;
using Sandbox;

namespace UnionInventory;

public record SlotView( string Id, string Label, int Quantity, int MaxStack, int Weight,
	string Description, string IconPath, string Category, bool Usable, bool CanSplit, bool EquipsBackpack, int Revision,
	int? BuyPrice = null, int? SellPrice = null, bool CanDrop = true, bool CanStore = true );
public record InventoryView( SlotView[] Bag, SlotView[] Backpack, SlotView[] Chest,
	long BagWeight, int BagMax, long BackpackWeight, int BackpackMax, long ChestWeight, int ChestMax,
	SlotView[] Hands, bool BackpackOwned, bool BackpackEquipped, int SelectedHand,
	int[] HandsRevisions, int[] BagRevisions, int[] BackpackRevisions, int[] ChestRevisions, int Session );
public enum InventoryAction { Move, Use, Drop, Pickup, Backpack, Delete }
public record InventoryFeedback( int RequestId, InventoryAction Action, TransferOutcome Outcome );

/// <summary>À placer sur l'objet réseau du joueur. Toutes les décisions sont prises par l'hôte.</summary>
public sealed partial class InventoryComponent : Component
{
	public const int HandCount = 9;
	public const int PocketCount = 6;
	public const int BackpackCount = 6;
	[Property] public int MaxWeight { get; set; } = 20000;
	[Property] public bool StartWithBackpack { get; set; } = true;
	[Property] public int BackpackMaxWeight { get; set; } = 15000;
	[Property] public ItemDefinition StarterItem { get; set; }
	[Property] public int StarterQuantity { get; set; } = 4;
	[Property] public ItemDefinition SecondStarterItem { get; set; }
	[Property] public int SecondStarterQuantity { get; set; } = 2;
	[Property] public ItemDefinition[] StarterHands { get; set; }
	[Property] public ItemDefinition[] StarterPockets { get; set; }

	/// <summary>Hôte : un objet utilisable vient d'être consommé.</summary>
	public event Action<InventoryComponent, ItemType> ItemUsed;

	/// <summary>Propriétaire : dernière vue reçue.</summary>
	public InventoryView View { get; private set; }
	public int Version { get; private set; }
	public InventoryFeedback LastFeedback { get; private set; }
	public event Action<InventoryFeedback> ActionCompleted;
	int _nextRequestId;
	public int FeedbackVersion { get; private set; }

	readonly RateLimiter _limiter = new();
	Container _hands;
	Container _bag;
	StorageComponent _open;

	Container Hands { get { EnsureCarried(); return _hands; } }
	Container Bag { get { EnsureCarried(); return _bag; } }

	// Mains et poches : une seule limite, MaxWeight.
	void EnsureCarried()
	{
		if ( _hands != null ) return;
		_hands = new Container( HandCount, MaxWeight );
		_bag = new Container( PocketCount, MaxWeight );
		Container.ShareLimit( _hands, _bag, MaxWeight );
	}

	protected override void OnStart()
	{
		if ( Networking.IsHost )
		{
			ApplyStarterKit();
			Push();
		}
		else if ( !IsProxy ) RequestRefresh();
	}

	bool _starterApplied;

	void ApplyStarterKit()
	{
		if ( _starterApplied ) return;
		_starterApplied = true;
		ItemDefinition.EnsureCatalog();
		if ( StartWithBackpack ) { Pack.SetOwned( true ); Pack.SetEquipped( true ); }
		BackpackVisible = Pack.Equipped;
		if ( StarterItem != null && StarterItem.IsCatalogued ) Hands.Add( StarterItem.ToType(), StarterQuantity );
		if ( StarterHands != null )
			foreach ( var item in StarterHands )
				if ( item != null && item.IsCatalogued ) Hands.Add( item.ToType(), 1 );
		if ( StarterPockets != null )
			foreach ( var item in StarterPockets )
				if ( item != null && item.IsCatalogued ) Bag.Add( item.ToType(), 1 );
		if ( Pack.Equipped && SecondStarterItem != null && SecondStarterItem.IsCatalogued ) Pack.Content.Add( SecondStarterItem.ToType(), SecondStarterQuantity );
	}

	/// <summary>Hôte uniquement. Un backpack plein doit être vidé avant d'être retiré.</summary>
	public bool SetBackpackEquipped( bool equipped )
	{
		if ( !Networking.IsHost || !IsReady ) return false;
		var undo = Pack.Snapshot();
		if ( !Pack.SetEquipped( equipped ) ) return false;
		if ( !Commit( undo ) ) { Push(); return false; }
		BackpackVisible = Pack.Equipped;
		Push();
		return true;
	}

	/// <summary>Attribue ou retire un sac au joueur. Un sac rempli doit être vidé avant son retrait.</summary>
	public bool SetBackpackOwned( bool owned )
	{
		if ( !Networking.IsHost || !IsReady ) return false;
		var undo = Pack.Snapshot();
		if ( !Pack.SetOwned( owned ) ) return false;
		if ( !Commit( undo ) ) { Push(); return false; }
		BackpackVisible = Pack.Equipped;
		Push();
		return true;
	}

	[Rpc.Host]
	public void RequestBackpackEquipped( bool equipped, int requestId = 0, int session = -1 )
	{
		if ( Allowed() && CurrentSession( session, requestId ) ) ApplyBackpackEquipped( equipped, requestId );
	}

	// Change à chaque chargement ou déchargement : une demande émise avant est refusée.
	int _session;

	bool CurrentSession( int session, int requestId, InventoryAction action = InventoryAction.Backpack )
	{
		if ( session == _session ) return true;
		CompleteAction( requestId, action, new( TransferResult.Changed, 1, 0 ) );
		return false;
	}

	void ApplyBackpackEquipped( bool equipped, int requestId )
	{
		if ( RefuseIfBlocked( requestId, InventoryAction.Backpack ) ) return;
		var result = !equipped && !Pack.IsEmpty
			? TransferResult.StackFull : SetBackpackEquipped( equipped ) ? TransferResult.Ok : TransferResult.Unavailable;
		CompleteAction( requestId, InventoryAction.Backpack, new( result, 1, result == TransferResult.Ok ? 1 : 0 ) );
	}

	public int EquipBackpack( bool equipped )
	{
		int requestId = ++_nextRequestId;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyBackpackEquipped( equipped, requestId );
		else RequestBackpackEquipped( equipped, requestId, View?.Session ?? -1 );
		return requestId;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _open == null ) return;
		if ( CanReach( _open ) ) return;
		_open = null;
		Push();
	}

	/// <summary>Hôte uniquement. Accepte tout Id du catalogue, externe compris.</summary>
	public bool Give( string itemId, int quantity )
	{
		return Networking.IsHost && UnionItems.Find( itemId ) is { } type && GiveType( type, quantity );
	}

	/// <summary>Hôte uniquement.</summary>
	public bool Give( ItemDefinition item, int quantity )
	{
		return Networking.IsHost && item != null && item.IsCatalogued && GiveType( item.ToType(), quantity );
	}

	bool GiveType( ItemType type, int quantity )
	{
		if ( !IsReady ) return false;
		var undo = Bag.Snapshot();
		if ( !Bag.Add( type, quantity ) ) return false;
		bool saved = Commit( undo );
		Push();
		return saved;
	}

	/// <summary>Règle du mode de jeu : true interdit au joueur toute manipulation (mort, entravé).</summary>
	public static Func<InventoryComponent, bool> InteractionBlocked { get; set; }
	/// <summary>Le mode de jeu utilise aussi les chiffres : l'inventaire les prend, sauf avec <see cref="GameKeyModifier"/>.</summary>
	public static bool SharedDigitKeys { get; set; }
	/// <summary>Règle du mode de jeu : true quand il verrouille l'équipement (table de jeu, objet saisi...). Il garde alors chiffres et molette.</summary>
	public static Func<InventoryComponent, bool> KeysReserved { get; set; }
	/// <summary>Maintenue avec un chiffre, cette touche laisse l'action au mode de jeu.</summary>
	public const string GameKeyModifier = "alt";
	/// <summary>Nom de l'équipement du mode de jeu tenu en main et rangeable, sinon null.</summary>
	public static Func<InventoryComponent, string> HeldEquipmentLabel { get; set; }
	/// <summary>Demande à l'hôte de ranger cet équipement.</summary>
	public static Action<InventoryComponent> StoreHeldRequest { get; set; }

	/// <summary>Demande à l'hôte de sortir (ou ranger) l'arme d'une case, sur appui d'un chiffre.</summary>
	public static Action<InventoryComponent, int> EquipHandRequest { get; set; }
	/// <summary>Inventaire affiché : les chiffres ne font que sélectionner.</summary>
	public static bool InventoryMenuOpen { get; set; }
	/// <summary>Case dont l'arme est actuellement sortie, sinon -1.</summary>
	[Sync( SyncFlags.FromHost )] public int DrawnHand { get; private set; } = -1;

	bool Blocked => InteractionBlocked?.Invoke( this ) == true;

	bool RefuseIfBlocked( int requestId, InventoryAction action )
	{
		if ( !Blocked ) return false;
		CompleteAction( requestId, action, new( TransferResult.Unavailable, 1, 0 ) );
		return true;
	}

	bool Allowed() => !(Networking.IsActive && Network.Owner == null)
		&& Rpc.Caller == Network.Owner && _limiter.TryTake( RealTime.Now );

	// Réévalué à chaque ouverture, opération et envoi de vue.
	bool CanReach( StorageComponent chest ) =>
		chest.IsValid() && Network.Owner != null && chest.Allows( Network.Owner )
		// Un personnage persistant ne peut pas transférer vers un coffre dont le contenu
		// ne serait pas sauvegardé : cela éviterait une perte silencieuse au redémarrage.
		&& (_characterId == Guid.Empty || chest.PersistenceReady)
		&& Vector3.DistanceBetween( WorldPosition, chest.WorldPosition ) <= chest.MaxDistance;

	/// <summary>Aucun obstacle entre le joueur et l'objet visé.</summary>
	bool CanSee( GameObject target )
	{
		var hit = Scene.Trace.Ray( WorldPosition + Vector3.Up * 48, target.WorldPosition + Vector3.Up * 4 )
			.IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( !hit.Hit ) return true;
		for ( var go = hit.GameObject; go.IsValid(); go = go.Parent )
			if ( go == target ) return true;
		return false;
	}

	Container Resolve( InventoryArea area ) => !IsReady ? null : area switch
	{
		InventoryArea.Pocket => Bag,
		InventoryArea.Hands => Hands,
		InventoryArea.Backpack => Pack.Equipped ? Pack.Content : null,
		InventoryArea.Chest => _open != null && CanReach( _open ) ? _open.Content : null,
		_ => null
	};

	[Rpc.Host]
	public void RequestRefresh()
	{
		if ( Allowed() ) Push();
	}

	[Rpc.Host]
	public void RequestOpen( StorageComponent chest )
	{
		if ( !Allowed() || Blocked || !IsReady || !chest.IsValid() || !CanReach( chest ) || !CanSee( chest.GameObject ) ) return;
		_open = chest;
		Push();
	}

	[Rpc.Host]
	public void RequestClose()
	{
		if ( !Allowed() ) return;
		_open = null;
		Push();
	}

	[Rpc.Host]
	public void RequestMove( InventoryArea fromArea, int fromSlot, InventoryArea toArea, int toSlot, int quantity, string itemId,
		int requestId = 0, int sourceRevision = -1, int targetRevision = -1 )
	{
		if ( !Allowed() ) return;
		// Un client doit toujours dire quelle version des deux cases il a vue.
		if ( sourceRevision < 0 || targetRevision < 0 )
		{
			CompleteAction( requestId, InventoryAction.Move, new( TransferResult.Changed, quantity, 0 ) );
			return;
		}
		ApplyMove( fromArea, fromSlot, toArea, toSlot, quantity, itemId, requestId, sourceRevision, targetRevision );
	}

	// En mode solo sans session, les actions peuvent être appliquées directement.
	public int Move( InventoryArea fromArea, int fromSlot, InventoryArea toArea, int toSlot, int quantity, string itemId,
		int sourceRevision = -1, int targetRevision = -1 )
	{
		int requestId = ++_nextRequestId;
		if ( !Networking.IsActive && Networking.IsHost )
			ApplyMove( fromArea, fromSlot, toArea, toSlot, quantity, itemId, requestId, sourceRevision, targetRevision );
		else RequestMove( fromArea, fromSlot, toArea, toSlot, quantity, itemId, requestId, sourceRevision, targetRevision );
		return requestId;
	}

	void ApplyMove( InventoryArea fromArea, int fromSlot, InventoryArea toArea, int toSlot, int quantity, string itemId,
		int requestId, int sourceRevision, int targetRevision )
	{
		if ( RefuseIfBlocked( requestId, InventoryAction.Move ) ) return;
		var from = Resolve( fromArea );
		var to = Resolve( toArea );
		int activeRevision = Hands.Revision( SelectedHand );
		var undoFrom = from?.Snapshot();
		var undoTo = to?.Snapshot();
		var result = (sourceRevision >= 0 && from != null && fromSlot >= 0 && fromSlot < from.Slots.Length
			&& from.Revision( fromSlot ) != sourceRevision) || (targetRevision >= 0 && to != null && toSlot >= 0
			&& toSlot < to.Slots.Length && to.Revision( toSlot ) != targetRevision)
			? new TransferOutcome( TransferResult.Changed, quantity, 0 )
			: ForbiddenInChest( fromArea, from, fromSlot, toArea, to, toSlot )
			? new TransferOutcome( TransferResult.Unavailable, quantity, 0 )
			: TransferService.MoveDetailed( from, fromSlot, to, toSlot, quantity, itemId );
		if ( result.Succeeded )
		{
			var chest = fromArea == InventoryArea.Chest || toArea == InventoryArea.Chest ? _open : null;
			if ( Commit( () => { undoFrom(); undoTo(); }, chest ) ) NotifyHandIfChanged( activeRevision );
			else result = new( TransferResult.Unavailable, quantity, 0 );
			Publish( chest );
		}
		CompleteAction( requestId, InventoryAction.Move, result );
	}

	// Vaut aussi pour un échange : la pile de destination repart dans le coffre.
	static bool ForbiddenInChest( InventoryArea fromArea, Container from, int fromSlot, InventoryArea toArea, Container to, int toSlot )
	{
		static ItemType At( Container c, int slot ) => c != null && slot >= 0 && slot < c.Slots.Length ? c.Slots[slot]?.Type : null;
		if ( toArea == InventoryArea.Chest && fromArea != InventoryArea.Chest ) return At( from, fromSlot ) is { CanStore: false };
		return fromArea == InventoryArea.Chest && toArea != InventoryArea.Chest && At( to, toSlot ) is { CanStore: false };
	}

	void CompleteAction( int requestId, InventoryAction action, TransferOutcome result )
	{
		if ( requestId == 0 ) return;
		Log.Info( $"[inventory] {Network.Owner?.SteamId.ToString() ?? "local"} {action} #{requestId} = {result.Result} ({result.Moved}/{result.Requested})" );
		if ( Network.Owner == null ) SetFeedback( requestId, action, result.Result, result.Requested, result.Moved );
		else ReceiveAction( requestId, action, result.Result, result.Requested, result.Moved );
	}

	[Rpc.Owner]
	void ReceiveAction( int requestId, InventoryAction action, TransferResult result, int requested, int moved )
		=> SetFeedback( requestId, action, result, requested, moved );

	void SetFeedback( int requestId, InventoryAction action, TransferResult result, int requested, int moved )
	{
		LastFeedback = new( requestId, action, new( result, requested, moved ) );
		FeedbackVersion++;
		ActionCompleted?.Invoke( LastFeedback );
	}

	[Rpc.Host]
	public void RequestDelete( int slot, string itemId, InventoryArea area = InventoryArea.Pocket, int requestId = 0, int revision = -1 )
	{
		if ( !Allowed() ) return;
		if ( revision < 0 ) { CompleteAction( requestId, InventoryAction.Delete, new( TransferResult.Changed, 0, 0 ) ); return; }
		ApplyDelete( slot, itemId, area, requestId, revision );
	}

	public int Delete( int slot, string itemId, InventoryArea area, int revision = -1 )
	{
		int requestId = ++_nextRequestId;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyDelete( slot, itemId, area, requestId, revision );
		else RequestDelete( slot, itemId, area, requestId, revision );
		return requestId;
	}

	void ApplyDelete( int slot, string itemId, InventoryArea area, int requestId, int revision )
	{
		if ( RefuseIfBlocked( requestId, InventoryAction.Delete ) ) return;
		var container = area == InventoryArea.Chest ? null : Resolve( area );
		var check = CheckActionSlot( container, slot, itemId, revision );
		if ( check != TransferResult.Ok ) { CompleteAction( requestId, InventoryAction.Delete, new( check, 0, 0 ) ); return; }
		int quantity = container.Slots[slot].Quantity;
		// Un objet qui ne peut pas être jeté ne doit pas pouvoir disparaître par suppression.
		if ( !container.Slots[slot].Type.CanDrop ) { CompleteAction( requestId, InventoryAction.Delete, new( TransferResult.Unavailable, quantity, 0 ) ); return; }
		int activeRevision = Hands.Revision( SelectedHand );
		var undo = container.Snapshot();
		var result = TransferService.Remove( container, slot, quantity, itemId );
		if ( result == TransferResult.Ok && !Commit( undo ) ) result = TransferResult.Unavailable;
		if ( result == TransferResult.Ok ) NotifyHandIfChanged( activeRevision );
		Log.Info( $"[inventory] suppression {itemId} = {result}" );
		Push();
		CompleteAction( requestId, InventoryAction.Delete, new( result, quantity, result == TransferResult.Ok ? quantity : 0 ) );
	}

	[Rpc.Host]
	public void RequestUse( int slot, string itemId, InventoryArea area = InventoryArea.Pocket,
		int requestId = 0, int sourceRevision = -1 )
	{
		if ( !Allowed() ) return;
		if ( sourceRevision < 0 ) { CompleteAction( requestId, InventoryAction.Use, new( TransferResult.Changed, 1, 0 ) ); return; }
		ApplyUse( slot, itemId, area, requestId, sourceRevision );
	}

	public int Use( int slot, string itemId, InventoryArea area, int sourceRevision = -1 )
	{
		int requestId = ++_nextRequestId;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyUse( slot, itemId, area, requestId, sourceRevision );
		else RequestUse( slot, itemId, area, requestId, sourceRevision );
		return requestId;
	}

	TransferResult CheckActionSlot( Container container, int slot, string itemId, int revision )
	{
		if ( container == null || container.IsClosed ) return TransferResult.Closed;
		if ( slot < 0 || slot >= container.Slots.Length ) return TransferResult.InvalidSlot;
		if ( container.Slots[slot] == null || container.Slots[slot].Type.Id != itemId || (revision >= 0 && container.Revision( slot ) != revision) )
			return TransferResult.Changed;
		return TransferResult.Ok;
	}

	void ApplyUse( int slot, string itemId, InventoryArea area, int requestId, int sourceRevision )
	{
		void Finish( TransferResult result, int used = 0 ) =>
			CompleteAction( requestId, InventoryAction.Use, new( result, 1, used ) );
		if ( RefuseIfBlocked( requestId, InventoryAction.Use ) ) return;
		var container = area == InventoryArea.Chest ? null : Resolve( area );
		var check = CheckActionSlot( container, slot, itemId, sourceRevision );
		if ( check != TransferResult.Ok ) { Finish( check ); return; }
		var type = container.Slots[slot]?.Type;
		if ( type == null || !type.Usable ) { Finish( TransferResult.NotUsable ); return; }
		if ( type.EquipsBackpack && (Pack.Owned || Pack.Find( type.BackpackTier ) == null) ) { Finish( TransferResult.Unavailable ); return; }
		// Comportement propre à la source de l'objet : il peut refuser avant et après la consommation.
		var behavior = type.EquipsBackpack ? null : UnionItems.BehaviorFor( type.Id );
		var used = new ItemStack { Type = type, Quantity = 1, Data = container.Slots[slot].Data };
		if ( behavior != null && !Guarded( () => behavior.CanUse( this, used ) ) ) { Finish( TransferResult.Unavailable ); return; }
		if ( !type.EquipsBackpack && !type.ConsumeOnUse )
		{
			if ( behavior != null && !Guarded( () => behavior.Use( this, used ) ) ) { Finish( TransferResult.Unavailable ); return; }
			ItemUsed?.Invoke( this, type );
			Push();
			Finish( TransferResult.Ok, 1 );
			return;
		}
		int activeRevision = Hands.Revision( SelectedHand );
		var undoContainer = container.Snapshot();
		var undoPack = Pack.Snapshot();
		void Undo() { undoPack(); undoContainer(); }
		var result = TransferService.Remove( container, slot, 1, itemId );
		if ( result == TransferResult.Ok && type.EquipsBackpack )
		{
			result = Pack.Replace( Pack.Find( type.BackpackTier ) );
			if ( result != TransferResult.Ok ) Undo();
		}
		if ( result == TransferResult.Ok && !Commit( Undo ) ) result = TransferResult.Unavailable;
		// L'effet n'est appliqué qu'une fois la consommation enregistrée.
		if ( result == TransferResult.Ok && behavior != null && !Guarded( () => behavior.Use( this, used ) ) )
		{
			Undo();
			SaveCharacterChange();
			result = TransferResult.Unavailable;
		}
		if ( result == TransferResult.Ok )
		{
			NotifyHandIfChanged( activeRevision );
			if ( type.EquipsBackpack ) BackpackVisible = true;
			else ItemUsed?.Invoke( this, type );
		}
		Push();
		Finish( result, result == TransferResult.Ok ? 1 : 0 );
	}

	static bool Guarded( Func<bool> call )
	{
		try { return call(); }
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Comportement d'objet en erreur : {e.Message}" );
			return false;
		}
	}

	/// <summary>
	/// Hôte : range un objet qu'un fournisseur retire de son propre système (arme en main...).
	/// <paramref name="remove"/> n'est appelé qu'une fois l'ajout sauvegardé ; s'il échoue, l'ajout est annulé.
	/// </summary>
	public TransferResult Deposit( string itemId, string data, Action remove, int preferredHand = -1 )
	{
		if ( !Networking.IsHost || !IsReady || remove == null || UnionItems.Find( itemId ) is not { } type )
			return TransferResult.Unavailable;
		// Une arme sortie par sa touche revient de préférence dans sa case.
		bool toSlot = preferredHand >= 0 && preferredHand < HandCount && Hands.Slots[preferredHand] == null
			&& Hands.CheckAdd( type, 1, data ) == TransferResult.Ok;
		var failure = TransferResult.Ok;
		var destination = toSlot ? Hands : null;
		if ( !toSlot )
			failure = TransferService.FindDestination( type, 1, data, out destination,
				Bag, Pack.Equipped ? Pack.Content : null, Hands );
		if ( destination == null ) return failure;
		int activeRevision = Hands.Revision( SelectedHand );
		var undo = destination.Snapshot();
		if ( toSlot ? !destination.AddAt( preferredHand, type, 1, data ) : !destination.Add( type, 1, data ) ) return failure;
		if ( !Commit( undo ) ) { Push(); return TransferResult.Unavailable; }
		try { remove(); }
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Retrait à la source impossible, rangement annulé : {e.Message}" );
			undo();
			SaveCharacterChange();
			Push();
			return TransferResult.Unavailable;
		}
		NotifyHandIfChanged( activeRevision );
		Push();
		return TransferResult.Ok;
	}

	/// <summary>Hôte : recharge le catalogue et met à jour les inventaires et coffres déjà en mémoire.</summary>
	public static void ReloadCatalog( Scene scene )
	{
		UnionItems.Refresh();
		if ( !Networking.IsHost || scene == null ) return;
		var inventories = scene.GetAllComponents<InventoryComponent>().ToList();
		foreach ( var chest in scene.GetAllComponents<StorageComponent>().ToList() )
			chest.Content.Retype( UnionItems.Find );
		foreach ( var inventory in inventories )
		{
			inventory.Hands.Retype( UnionItems.Find );
			inventory.Bag.Retype( UnionItems.Find );
			inventory.Pack.Content.Retype( UnionItems.Find );
			inventory.Push();
		}
	}

	// Le coffre a changé : tous les joueurs qui l'ont ouvert reçoivent la nouvelle vue.
	void Publish( StorageComponent chest )
	{
		Push();
		if ( chest == null ) return;
		foreach ( var other in Scene.GetAllComponents<InventoryComponent>() )
			if ( other != this && other._open == chest ) other.Push();
	}

	static SlotView[] Slots( Container c ) =>
		c?.Slots.Select( (s, i) => s == null ? null : new SlotView( s.Type.Id, s.Type.Label, s.Quantity,
			s.Type.MaxStack, s.Type.Weight, s.Type.Description, s.Type.IconPath, s.Type.Category,
			s.Type.Usable, s.Type.CanSplit, s.Type.EquipsBackpack, c.Revision( i ),
			s.Type.BuyPrice, s.Type.SellPrice, s.Type.CanDrop, s.Type.CanStore ) ).ToArray();

	void Push()
	{
		var chest = _open != null && CanReach( _open ) ? _open.Content : null;
		var backpack = Pack.Equipped ? Pack.Content : null;
		var view = new InventoryView( Slots( Bag ), Slots( backpack ), Slots( chest ),
			Bag.Load, Bag.MaxWeight, backpack?.Weight ?? 0, backpack?.MaxWeight ?? 0,
			chest?.Weight ?? 0, chest?.MaxWeight ?? 0, Slots( Hands ), Pack.Owned, Pack.Equipped, SelectedHand,
			Hands.CaptureRevisions(), Bag.CaptureRevisions(), backpack?.CaptureRevisions(), chest?.CaptureRevisions(), _session );
		if ( Network.Owner == null )
		{
			View = view;
			Version++;
		}
		else Receive( Json.Serialize( view ) );
	}

	[Rpc.Owner]
	void Receive( string json )
	{
		if ( Rpc.Caller != null && !Rpc.Caller.IsHost ) return;
		View = Json.Deserialize<InventoryView>( json );
		if ( View != null ) ApplyHandView( View.SelectedHand );
		Version++;
	}
}
