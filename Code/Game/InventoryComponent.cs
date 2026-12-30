using System;
using System.Linq;
using Sandbox;

namespace UnionInventory;

public record SlotView( string Id, string Label, int Quantity, int MaxStack, int Weight,
	string Description, string IconPath, string Category, bool Usable, bool CanSplit, bool EquipsBackpack, int Revision );
public enum InventoryArea { Pocket, Backpack, Chest, Hands }
public record InventoryView( SlotView[] Bag, SlotView[] Backpack, SlotView[] Chest,
	long BagWeight, int BagMax, long BackpackWeight, int BackpackMax, long ChestWeight, int ChestMax,
	SlotView[] Hands, bool BackpackOwned, bool BackpackEquipped, int SelectedHand,
	int[] HandsRevisions, int[] BagRevisions, int[] BackpackRevisions, int[] ChestRevisions );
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
	Container _backpack;
	bool _backpackOwned;
	bool _backpackEquipped;
	StorageComponent _open;

	Container Hands => _hands ??= new Container( HandCount, int.MaxValue );
	Container Bag => _bag ??= new Container( PocketCount, MaxWeight );
	Container Backpack => _backpack ??= new Container( BackpackCount, BackpackMaxWeight );

	protected override void OnStart()
	{
		if ( Networking.IsHost )
		{
			ItemDefinition.EnsureCatalog();
			_backpackOwned = _backpackEquipped = StartWithBackpack;
			BackpackVisible = _backpackEquipped;
			if ( StarterItem != null && StarterItem.IsCatalogued ) Hands.Add( StarterItem.ToType(), StarterQuantity );
			if ( StarterHands != null )
				foreach ( var item in StarterHands )
					if ( item != null && item.IsCatalogued ) Hands.Add( item.ToType(), 1 );
			if ( StarterPockets != null )
				foreach ( var item in StarterPockets )
					if ( item != null && item.IsCatalogued ) Bag.Add( item.ToType(), 1 );
			if ( _backpackEquipped && SecondStarterItem != null && SecondStarterItem.IsCatalogued ) Backpack.Add( SecondStarterItem.ToType(), SecondStarterQuantity );
			Push();
		}
		else if ( !IsProxy ) RequestRefresh();
	}

	/// <summary>Hôte uniquement. Un backpack plein doit être vidé avant d'être retiré.</summary>
	public bool SetBackpackEquipped( bool equipped )
	{
		if ( !Networking.IsHost ) return false;
		if ( equipped && !_backpackOwned ) return false;
		if ( !equipped && _backpack != null && _backpack.Slots.Any( s => s != null ) ) return false;
		_backpackEquipped = equipped;
		BackpackVisible = equipped && _backpackOwned;
		SaveCharacterChange();
		Push();
		return true;
	}

	/// <summary>Attribue ou retire un sac au joueur. Un sac rempli doit être vidé avant son retrait.</summary>
	public bool SetBackpackOwned( bool owned )
	{
		if ( !Networking.IsHost ) return false;
		if ( !owned && !SetBackpackEquipped( false ) ) return false;
		_backpackOwned = owned;
		SaveCharacterChange();
		Push();
		return true;
	}

	[Rpc.Host]
	public void RequestBackpackEquipped( bool equipped, int requestId = 0 )
	{
		if ( Allowed() ) ApplyBackpackEquipped( equipped, requestId );
	}

	void ApplyBackpackEquipped( bool equipped, int requestId )
	{
		var result = !equipped && _backpack != null && _backpack.Slots.Any( s => s != null )
			? TransferResult.StackFull : SetBackpackEquipped( equipped ) ? TransferResult.Ok : TransferResult.Unavailable;
		CompleteAction( requestId, InventoryAction.Backpack, new( result, 1, result == TransferResult.Ok ? 1 : 0 ) );
	}

	public int EquipBackpack( bool equipped )
	{
		int requestId = ++_nextRequestId;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyBackpackEquipped( equipped, requestId );
		else RequestBackpackEquipped( equipped, requestId );
		return requestId;
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || _open == null ) return;
		if ( CanReach( _open ) ) return;
		_open = null;
		Push();
	}

	/// <summary>Hôte uniquement.</summary>
	public bool Give( ItemDefinition item, int quantity )
	{
		if ( !Networking.IsHost || item == null || !item.IsCatalogued || !Bag.Add( item.ToType(), quantity ) ) return false;
		SaveCharacterChange();
		Push();
		return true;
	}

	bool Allowed() => Rpc.Caller == Network.Owner && _limiter.TryTake( RealTime.Now );

	bool CanReach( StorageComponent chest ) =>
		chest.IsValid() && Network.Owner != null && chest.CanAccess( Network.Owner )
		&& Vector3.DistanceBetween( WorldPosition, chest.WorldPosition ) <= chest.MaxDistance;

	Container Resolve( InventoryArea area ) => area switch
	{
		InventoryArea.Pocket => Bag,
		InventoryArea.Hands => Hands,
		InventoryArea.Backpack => _backpackEquipped ? Backpack : null,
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
		if ( !Allowed() || !chest.IsValid() || !CanReach( chest ) ) return;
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
		var from = Resolve( fromArea );
		var to = Resolve( toArea );
		int activeRevision = Hands.Revision( SelectedHand );
		var result = (sourceRevision >= 0 && from != null && fromSlot >= 0 && fromSlot < from.Slots.Length
			&& from.Revision( fromSlot ) != sourceRevision) || (targetRevision >= 0 && to != null && toSlot >= 0
			&& toSlot < to.Slots.Length && to.Revision( toSlot ) != targetRevision)
			? new TransferOutcome( TransferResult.Changed, quantity, 0 )
			: TransferService.MoveDetailed( from, fromSlot, to, toSlot, quantity, itemId );
		if ( result.Succeeded )
		{
			NotifyHandIfChanged( activeRevision );
			Publish( fromArea == InventoryArea.Chest || toArea == InventoryArea.Chest );
		}
		CompleteAction( requestId, InventoryAction.Move, result );
	}

	void CompleteAction( int requestId, InventoryAction action, TransferOutcome result )
	{
		if ( requestId == 0 ) return;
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
		var container = area == InventoryArea.Chest ? null : Resolve( area );
		var check = CheckActionSlot( container, slot, itemId, revision );
		if ( check != TransferResult.Ok ) { CompleteAction( requestId, InventoryAction.Delete, new( check, 0, 0 ) ); return; }
		int quantity = container.Slots[slot].Quantity;
		int activeRevision = Hands.Revision( SelectedHand );
		var result = TransferService.Remove( container, slot, quantity, itemId );
		NotifyHandIfChanged( activeRevision );
		Log.Info( $"[inventory] suppression {itemId} = {result}" );
		if ( result == TransferResult.Ok ) SaveCharacterChange();
		Push();
		CompleteAction( requestId, InventoryAction.Delete, new( result, quantity, result == TransferResult.Ok ? quantity : 0 ) );
	}

	[Rpc.Host]
	public void RequestUse( int slot, string itemId, InventoryArea area = InventoryArea.Pocket,
		int requestId = 0, int sourceRevision = -1 )
	{
		if ( !Allowed() ) return;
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
		var container = area == InventoryArea.Chest ? null : Resolve( area );
		var check = CheckActionSlot( container, slot, itemId, sourceRevision );
		if ( check != TransferResult.Ok ) { Finish( check ); return; }
		var type = container.Slots[slot]?.Type;
		if ( type == null || !type.Usable ) { Finish( TransferResult.NotUsable ); return; }
		if ( type.EquipsBackpack && _backpackOwned ) { Finish( TransferResult.Unavailable ); return; }
		if ( !type.EquipsBackpack && !type.ConsumeOnUse )
		{
			ItemUsed?.Invoke( this, type );
			Push();
			Finish( TransferResult.Ok, 1 );
			return;
		}
		int activeRevision = Hands.Revision( SelectedHand );
		var result = TransferService.Remove( container, slot, 1, itemId );
		if ( result == TransferResult.Ok )
		{
			if ( type.EquipsBackpack )
			{
				_backpackOwned = _backpackEquipped = true;
				BackpackVisible = true;
			}
			else ItemUsed?.Invoke( this, type );
		}
		NotifyHandIfChanged( activeRevision );
		if ( result == TransferResult.Ok ) SaveCharacterChange();
		Push();
		Finish( result, result == TransferResult.Ok ? 1 : 0 );
	}

	// Le coffre a changé : tous les joueurs qui l'ont ouvert reçoivent la nouvelle vue.
	void Publish( bool chestChanged )
	{
		if ( chestChanged ) SaveChestTransfer( _open );
		else SaveCharacterChange();
		Push();
		if ( !chestChanged || _open == null ) return;
		foreach ( var other in Scene.GetAllComponents<InventoryComponent>() )
			if ( other != this && other._open == _open ) other.Push();
	}

	static SlotView[] Slots( Container c ) =>
		c?.Slots.Select( (s, i) => s == null ? null : new SlotView( s.Type.Id, s.Type.Label, s.Quantity,
			s.Type.MaxStack, s.Type.Weight, s.Type.Description, s.Type.IconPath, s.Type.Category,
			s.Type.Usable, s.Type.CanSplit, s.Type.EquipsBackpack, c.Revision( i ) ) ).ToArray();

	void Push()
	{
		var chest = _open != null && CanReach( _open ) ? _open.Content : null;
		var backpack = _backpackEquipped ? Backpack : null;
		var view = new InventoryView( Slots( Bag ), Slots( backpack ), Slots( chest ),
			Bag.Weight, Bag.MaxWeight, backpack?.Weight ?? 0, backpack?.MaxWeight ?? 0,
			chest?.Weight ?? 0, chest?.MaxWeight ?? 0, Slots( Hands ), _backpackOwned, _backpackEquipped, SelectedHand,
			Hands.CaptureRevisions(), Bag.CaptureRevisions(), backpack?.CaptureRevisions(), chest?.CaptureRevisions() );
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
