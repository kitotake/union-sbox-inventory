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
		if ( string.IsNullOrWhiteSpace( id ) || quantity <= 0 )
			throw new ArgumentException( "Identifiant ou quantité d'objet au sol invalide." );

		ItemId = id;
		Quantity = quantity;
		LifetimeSeconds = Math.Max( 0, lifetime );
		Claimed = false;
		ResetLifetime();
	}

	protected override void OnValidate()
	{
		LifetimeSeconds = Math.Max( 0, LifetimeSeconds );
	}

	public void MarkClaimed() => Claimed = true;

	protected override void OnUpdate()
	{
		if ( !Networking.IsHost ) return;
		if ( string.IsNullOrWhiteSpace( ItemId ) || Quantity <= 0 )
		{
			GameObject.Destroy();
			return;
		}
		if ( _expiresAt > 0 && RealTime.Now >= _expiresAt )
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
		if ( !Allowed() ) return;
		if ( sourceRevision < 0 ) { CompleteAction( requestId, InventoryAction.Drop, new( TransferResult.Changed, 0, 0 ) ); return; }
		ApplyDrop( area, slot, itemId, requestId, sourceRevision );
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
		if ( RefuseIfBlocked( requestId, InventoryAction.Drop ) ) return;
		var container = area == InventoryArea.Chest ? null : Resolve( area );
		var check = CheckActionSlot( container, slot, itemId, sourceRevision );
		if ( check != TransferResult.Ok ) { Finish( check ); return; }
		var type = UnionItems.Find( itemId );
		if ( type == null || !type.CanDrop ) { Finish( TransferResult.Unavailable ); return; }
		if ( !TryDropPosition( out var position ) ) { Finish( TransferResult.NoDropPosition ); return; }
		int quantity = container.Slots[slot].Quantity;
		var result = ReleaseToWorld( container, slot, type, position, DroppedItemLifetimeSeconds );
		Finish( result, quantity, result == TransferResult.Ok ? quantity : 0 );
	}

	/// <summary>
	/// Hôte : pose au sol les objets qu'une règle du mode de jeu retire au joueur (mort, arrestation).
	/// Un objet qui ne peut pas être posé reste dans l'inventaire. Ces dépôts n'expirent pas : le joueur ne les a pas choisis.
	/// </summary>
	public int ForceDrop( Func<ItemStack, bool> match, Vector3 position )
	{
		if ( !Networking.IsHost || !IsReady || match == null ) return 0;
		int count = 0;
		foreach ( var container in new[] { Hands, Bag, Pack.Content } )
			for ( int slot = 0; slot < container.Slots.Length; slot++ )
			{
				var stack = container.Slots[slot];
				// Source absente : posé au sol, il ne pourrait plus être ramassé.
				if ( stack == null || !match( stack ) || UnionItems.Find( stack.Type.Id ) is not { } type ) continue;
				var spread = new Vector3( count % 3 * 14, count / 3 * 14, 8 );
				if ( ReleaseToWorld( container, slot, type, position + spread, 0 ) == TransferResult.Ok ) count++;
			}
		return count;
	}

	// Retire la pile entière et la fait apparaître dans le monde. En cas d'échec, elle reste en place.
	TransferResult ReleaseToWorld( Container container, int slot, ItemType type, Vector3 position, float lifetime )
	{
		var stack = container.Slots[slot];
		var itemId = stack.Type.Id;
		var definition = ItemDefinition.Find( itemId );
		// Objet natif : on recrée son prefab avec son état, sans passer par WorldInventoryItem.
		bool native = itemId.StartsWith( SandboxItemProvider.Id + ":" ) && stack.Data != null;

		// L'objet du monde est préparé désactivé, puis activé seulement après la sauvegarde du retrait.
		GameObject dropped = null;
		try
		{
			if ( native ) dropped = SandboxItemProvider.Prepare( Scene, stack.Data, position );
			else
			{
				if ( definition != null && definition.DropPrefab.IsValid() )
					dropped = definition.DropPrefab.Clone( new Transform( position ), startEnabled: false );
				else
				{
					dropped = new GameObject( false, type.Label );
					dropped.WorldPosition = position;
					dropped.Components.Create<ModelRenderer>().Model =
						definition?.WorldModel ?? UnionItems.BehaviorFor( itemId )?.WorldModel( itemId ) ?? Model.Load( type.EquipsBackpack
							? "models/clothing/community/tactical_backpack/tactical_backpack_male.vmdl"
							: "models/dev/box.vmdl" );
					dropped.Components.Create<BoxCollider>();
					dropped.Components.Create<Rigidbody>();
				}
				var worldItem = dropped.GetComponent<WorldInventoryItem>( true ) ?? dropped.Components.Create<WorldInventoryItem>();
				worldItem.Initialize( itemId, stack.Quantity, lifetime );
				worldItem.Data = stack.Data;
			}
		}
		catch ( Exception e )
		{
			if ( dropped.IsValid() ) dropped.Destroy();
			dropped = null;
			Log.Error( $"[inventory] Dépôt impossible : {e.Message}" );
		}
		if ( !dropped.IsValid() ) return TransferResult.Unavailable;

		int quantity = stack.Quantity;
		int activeRevision = Hands.Revision( SelectedHand );
		var undo = container.Snapshot();
		if ( TransferService.Remove( container, slot, quantity, itemId ) != TransferResult.Ok || !Commit( undo ) )
		{
			dropped.Destroy();
			Push();
			return TransferResult.Unavailable;
		}
		try { SandboxItemProvider.Activate( dropped ); }
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Dépôt impossible, objet rendu : {e.Message}" );
			dropped.Destroy();
			undo();
			SaveCharacterChange();
			Push();
			return TransferResult.Unavailable;
		}
		NotifyHandIfChanged( activeRevision );
		Push();
		return TransferResult.Ok;
	}

	[Rpc.Host]
	public void RequestPickup( WorldInventoryItem item, int requestId = 0, int session = -1 )
	{
		if ( Allowed() && CurrentSession( session, requestId, InventoryAction.Pickup ) ) ApplyPickup( item, requestId );
	}

	public int Pickup( WorldInventoryItem item )
	{
		int requestId = ++_nextRequestId;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyPickup( item, requestId );
		else RequestPickup( item, requestId, View?.Session ?? -1 );
		return requestId;
	}

	void ApplyPickup( WorldInventoryItem item, int requestId )
	{
		void Finish( TransferResult result, int requested = 0, int moved = 0 ) =>
			CompleteAction( requestId, InventoryAction.Pickup, new( result, requested, moved ) );
		if ( RefuseIfBlocked( requestId, InventoryAction.Pickup ) ) return;
		if ( !IsReady || !item.IsValid() || item.Claimed || item.GameObject.IsDestroyed || item.Quantity <= 0 ||
			Vector3.DistanceBetween( WorldPosition, item.WorldPosition ) > 180 || !CanSee( item.GameObject ) )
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
		var undo = destination.Snapshot();
		if ( !destination.Add( type, quantity, item.Data ) ) { Finish( failure, quantity ); return; }
		// Sauvegarde d'abord : en cas d'échec, l'objet reste dans le monde.
		if ( !Commit( undo ) ) { Push(); Finish( TransferResult.Unavailable, quantity ); return; }
		item.MarkClaimed();
		item.GameObject.Destroy();
		NotifyHandIfChanged( activeRevision );
		Push();
		Finish( TransferResult.Ok, quantity, quantity );
	}
}
