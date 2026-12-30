using System;
using Sandbox;

namespace UnionInventory;

/// <summary>Objet déposé dans le monde, récupérable par interaction.</summary>
public sealed class WorldInventoryItem : Component, Component.IPressable
{
	[Sync( SyncFlags.FromHost )] public string ItemId { get; set; }
	[Sync( SyncFlags.FromHost )] public int Quantity { get; set; }
	[Property] public float LifetimeSeconds { get; set; } = 300f;
	public bool Claimed { get; private set; }
	/// <summary>État de l'objet, connu de l'hôte seulement.</summary>
	public string Data { get; set; }
	float _expiresAt;

	protected override void OnStart() => ResetLifetime();

	void ResetLifetime() => _expiresAt = LifetimeSeconds > 0 ? RealTime.Now + LifetimeSeconds : 0;

	public void Initialize( string id, int quantity, float lifetime )
	{
		ItemId = id;
		Quantity = quantity;
		LifetimeSeconds = lifetime;
		Claimed = false;
		ResetLifetime();
	}

	public void MarkClaimed() => Claimed = true;

	protected override void OnUpdate()
	{
		if ( Networking.IsHost && (_expiresAt > 0 && RealTime.Now >= _expiresAt) )
			GameObject.Destroy();
	}

	bool IPressable.Press( IPressable.Event e )
	{
		var inventory = e.Source.Components.GetInAncestorsOrSelf<InventoryComponent>();
		if ( !inventory.IsValid() ) return false;
		inventory.Pickup( this );
		return true;
	}
}

public sealed partial class InventoryComponent
{
	[Property] public float DroppedItemLifetimeSeconds { get; set; } = 300f;

	[Rpc.Host]
	public void RequestDrop( InventoryArea area, int slot, string itemId, int requestId = 0, int sourceRevision = -1 )
	{
		if ( Allowed() ) ApplyDrop( area, slot, itemId, requestId, sourceRevision );
	}

	public int Drop( InventoryArea area, int slot, string itemId, int sourceRevision = -1 )
	{
		int requestId = ++_nextRequestId;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyDrop( area, slot, itemId, requestId, sourceRevision );
		else RequestDrop( area, slot, itemId, requestId, sourceRevision );
		return requestId;
	}

	bool TryDropPosition( out Vector3 position )
	{
		position = default;
		var direction = WorldRotation.Forward;
		var start = WorldPosition + Vector3.Up * 32;
		var forward = Scene.Trace.Ray( start, start + direction * 60 ).Radius( 4 )
			.IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( forward.StartedSolid ) return false;
		var candidate = forward.Hit ? forward.EndPosition - direction * 6 : forward.EndPosition;
		var ground = Scene.Trace.Ray( candidate + Vector3.Up * 16, candidate - Vector3.Up * 96 )
			.Radius( 4 ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( !ground.Hit || ground.StartedSolid ) return false;
		position = ground.EndPosition + ground.Normal * 5;
		return true;
	}

	void ApplyDrop( InventoryArea area, int slot, string itemId, int requestId, int sourceRevision )
	{
		void Finish( TransferResult result, int requested = 0, int moved = 0 ) =>
			CompleteAction( requestId, InventoryAction.Drop, new( result, requested, moved ) );
		var container = area == InventoryArea.Chest ? null : Resolve( area );
		var check = CheckActionSlot( container, slot, itemId, sourceRevision );
		if ( check != TransferResult.Ok ) { Finish( check ); return; }
		var stack = container.Slots[slot];
		var definition = ItemDefinition.Find( itemId );
		var type = UnionItems.Find( itemId );
		// Objet natif : on recrée son prefab avec son état, sans passer par WorldInventoryItem.
		bool native = itemId.StartsWith( SandboxItemProvider.Id + ":" ) && stack.Data != null;
		if ( type == null ) { Finish( TransferResult.Unavailable ); return; }
		if ( !TryDropPosition( out var position ) ) { Finish( TransferResult.NoDropPosition ); return; }

		if ( native )
		{
			if ( !SandboxItemProvider.TrySpawn( Scene, stack.Data, position ) ) { Finish( TransferResult.Unavailable ); return; }
			RemoveDropped( container, slot, itemId );
			Finish( TransferResult.Ok, 1, 1 );
			return;
		}

		GameObject dropped = null;
		try
		{
			if ( definition != null && definition.DropPrefab.IsValid() ) dropped = definition.DropPrefab.Clone( position );
			else
			{
				dropped = new GameObject( true, type.Label );
				dropped.WorldPosition = position;
				dropped.Components.Create<ModelRenderer>().Model =
					definition?.WorldModel ?? Model.Load( type.EquipsBackpack
						? "models/clothing/community/tactical_backpack/tactical_backpack_male.vmdl"
						: "models/dev/box.vmdl" );
				dropped.Components.Create<BoxCollider>();
				dropped.Components.Create<Rigidbody>();
			}
			if ( !dropped.IsValid() ) { Finish( TransferResult.Unavailable ); return; }
			var worldItem = dropped.Components.Get<WorldInventoryItem>() ?? dropped.Components.Create<WorldInventoryItem>();
			worldItem.Initialize( itemId, stack.Quantity, DroppedItemLifetimeSeconds );
			worldItem.Data = stack.Data;
			if ( Networking.IsActive ) dropped.NetworkSpawn();
		}
		catch ( Exception e )
		{
			if ( dropped.IsValid() ) dropped.Destroy();
			Log.Error( $"[inventory] Dépôt impossible : {e.Message}" );
			Finish( TransferResult.Unavailable );
			return;
		}
		int quantity = stack.Quantity;
		RemoveDropped( container, slot, itemId );
		Finish( TransferResult.Ok, quantity, quantity );
	}

	void RemoveDropped( Container container, int slot, string itemId )
	{
		int activeRevision = Hands.Revision( SelectedHand );
		TransferService.Remove( container, slot, container.Slots[slot].Quantity, itemId );
		NotifyHandIfChanged( activeRevision );
		SaveCharacterChange();
		Push();
	}

	[Rpc.Host]
	public void RequestPickup( WorldInventoryItem item, int requestId = 0 )
	{
		if ( Allowed() ) ApplyPickup( item, requestId );
	}

	public int Pickup( WorldInventoryItem item )
	{
		int requestId = ++_nextRequestId;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyPickup( item, requestId );
		else RequestPickup( item, requestId );
		return requestId;
	}

	void ApplyPickup( WorldInventoryItem item, int requestId )
	{
		void Finish( TransferResult result, int requested = 0, int moved = 0 ) =>
			CompleteAction( requestId, InventoryAction.Pickup, new( result, requested, moved ) );
		if ( !item.IsValid() || item.Claimed || item.Quantity <= 0 ||
			Vector3.DistanceBetween( WorldPosition, item.WorldPosition ) > 180 )
		{
			Finish( TransferResult.Unavailable );
			return;
		}
		var type = UnionItems.Find( item.ItemId );
		if ( type == null ) { Finish( TransferResult.Unavailable ); return; }
		int quantity = item.Quantity;
		var failure = TransferService.FindDestination( type, quantity, item.Data, out var destination,
			Bag, Pack.Equipped ? Pack.Content : null, type.Usable ? Hands : null );
		if ( destination == null ) { Finish( failure, quantity ); return; }
		int activeRevision = Hands.Revision( SelectedHand );
		if ( !destination.Add( type, quantity, item.Data ) ) { Finish( failure, quantity ); return; }
		item.MarkClaimed();
		item.GameObject.Destroy();
		NotifyHandIfChanged( activeRevision );
		SaveCharacterChange();
		Push();
		Finish( TransferResult.Ok, quantity, quantity );
	}
}
