using System;
using System.Collections.Generic;
using System.Linq;

namespace UnionInventory;

/// <summary>Stockage durable. Un retour false signale une erreur de lecture ou d'écriture ; data null : jamais sauvegardé.</summary>
public interface IInventoryStore
{
	bool TryLoad( Guid character, out CharacterInventoryData data );
	bool TryLoadChest( Guid chest, out ChestInventoryData data );
	bool Save( Guid character, CharacterInventoryData data );
	bool SaveWithChest( Guid character, CharacterInventoryData data, Guid chest, ChestInventoryData chestData );
}

public sealed record WorldDrop( Guid Id, ItemType Type, int Quantity, double ExpiresAt, string Data = null );

/// <summary>
/// Autorité serveur. <c>player</c> doit venir de l'appelant réseau, jamais d'un paramètre envoyé par le client.
/// </summary>
public sealed class InventoryServer
{
	sealed class Session
	{
		public Guid Character;
		public PlayerInventory Inventory;
		public Guid? Chest;
		public readonly RateLimiter Limiter = new();
	}

	sealed record ChestEntry( Container Content, Func<long, bool> CanAccess );

	public const double DropLifetime = 300;

	readonly IInventoryStore _store;
	readonly Func<string, ItemType> _find;
	readonly Func<long, Guid, bool> _inRange;
	readonly Dictionary<long, Session> _sessions = new();
	readonly Dictionary<Guid, ChestEntry> _chests = new();
	readonly Dictionary<Guid, WorldDrop> _drops = new();
	// Inventaires dont l'écriture a échoué à la déconnexion : la mémoire fait foi.
	readonly Dictionary<Guid, PlayerInventory> _unsaved = new();

	/// <summary><paramref name="inRange"/> : le joueur est-il assez près du coffre ou de l'objet au sol ?</summary>
	public InventoryServer( IInventoryStore store, Func<string, ItemType> find, Func<long, Guid, bool> inRange )
	{
		_store = store;
		_find = find;
		_inRange = inRange;
	}

	public PlayerInventory Inventory( long player ) => _sessions.TryGetValue( player, out var s ) ? s.Inventory : null;
	public Container Chest( Guid id ) => _chests.TryGetValue( id, out var c ) ? c.Content : null;

	public bool Join( long player, Guid character )
	{
		if ( character == Guid.Empty || _sessions.ContainsKey( player ) || _sessions.Values.Any( s => s.Character == character ) )
			return false;
		if ( !_unsaved.Remove( character, out var inventory ) )
		{
			if ( !_store.TryLoad( character, out var data ) ) return false;
			if ( data == null ) inventory = new PlayerInventory();
			else if ( !PlayerInventory.TryRestore( data, _find, out inventory, out _ ) ) return false;
		}
		_sessions.Add( player, new Session { Character = character, Inventory = inventory } );
		return true;
	}

	/// <summary>false : la sauvegarde a échoué, l'inventaire est conservé en mémoire.</summary>
	public bool Leave( long player )
	{
		if ( !_sessions.Remove( player, out var session ) ) return false;
		if ( _store.Save( session.Character, session.Inventory.Capture() ) ) return true;
		_unsaved[session.Character] = session.Inventory;
		return false;
	}

	public bool RegisterChest( Guid id, int slots, int maxWeight, Func<long, bool> canAccess )
	{
		if ( id == Guid.Empty || canAccess == null || slots < 1 || slots > 200 || _chests.ContainsKey( id ) ) return false;
		if ( !_store.TryLoadChest( id, out var data ) ) return false;
		var content = new Container( slots, maxWeight );
		if ( data != null && (!InventorySaveCodec.IsSupported( data.Version ) ||
			!InventorySaveCodec.TryRestore( data.Slots, slots, maxWeight, _find, out content, out _ )) )
			return false;
		_chests.Add( id, new ChestEntry( content, canAccess ) );
		return true;
	}

	bool Allowed( long player, double now, out Session session ) =>
		_sessions.TryGetValue( player, out session ) && session.Limiter.TryTake( now );

	bool CanReach( long player, Guid chest ) =>
		_chests.TryGetValue( chest, out var c ) && c.CanAccess( player ) && _inRange( player, chest );

	public bool Open( long player, Guid chest, double now )
	{
		if ( !Allowed( player, now, out var session ) || !CanReach( player, chest ) ) return false;
		session.Chest = chest;
		return true;
	}

	Container Resolve( long player, Session session, InventoryArea area )
	{
		if ( area != InventoryArea.Chest ) return session.Inventory.Get( area );
		return session.Chest is { } id && CanReach( player, id ) ? _chests[id].Content : null;
	}

	static bool Stale( Container c, int slot, int revision ) =>
		revision >= 0 && c != null && slot >= 0 && slot < c.Slots.Length && c.Revision( slot ) != revision;

	public TransferOutcome Move( long player, InventoryArea fromArea, int fromSlot, InventoryArea toArea, int toSlot,
		int quantity, string itemId, double now, int sourceRevision = -1, int targetRevision = -1 )
	{
		if ( !Allowed( player, now, out var session ) ) return new( TransferResult.Unavailable, quantity, 0 );
		var from = Resolve( player, session, fromArea );
		var to = Resolve( player, session, toArea );
		if ( Stale( from, fromSlot, sourceRevision ) || Stale( to, toSlot, targetRevision ) )
			return new( TransferResult.Changed, quantity, 0 );
		var undoFrom = Snapshot( from );
		var undoTo = Snapshot( to );
		var outcome = TransferService.MoveDetailed( from, fromSlot, to, toSlot, quantity, itemId );
		if ( !outcome.Succeeded || Persist( session, fromArea == InventoryArea.Chest || toArea == InventoryArea.Chest ) )
			return outcome;
		undoFrom();
		undoTo();
		return new( TransferResult.Unavailable, quantity, 0 );
	}

	static Action Snapshot( Container c )
	{
		if ( c == null ) return () => { };
		var saved = c.Slots.Select( s => s == null ? null : new ItemStack { Type = s.Type, Quantity = s.Quantity, Data = s.Data } ).ToArray();
		return () =>
		{
			for ( int i = 0; i < saved.Length; i++ ) { c.Slots[i] = saved[i]; c.Touch( i ); }
		};
	}

	bool Persist( Session session, bool chestChanged )
	{
		if ( chestChanged && session.Chest is { } id )
			return _store.SaveWithChest( session.Character, session.Inventory.Capture(), id, new ChestInventoryData
			{
				Version = InventorySaveCodec.CurrentVersion,
				Slots = InventorySaveCodec.Capture( _chests[id].Content )
			} );
		return _store.Save( session.Character, session.Inventory.Capture() );
	}

	public bool Select( long player, int hand, double now ) =>
		Allowed( player, now, out var session ) && session.Inventory.Select( hand );

	public TransferResult Use( long player, InventoryArea area, int slot, string itemId, double now, out ItemType used, int revision = -1 )
	{
		used = null;
		if ( !Allowed( player, now, out var session ) ) return TransferResult.Unavailable;
		var inventory = session.Inventory;
		var undo = Snapshot( inventory.Get( area ) );
		var undoBag = inventory.Bag.Snapshot();
		var result = inventory.Use( area, slot, itemId, out used, revision );
		if ( result != TransferResult.Ok || Persist( session, false ) ) return result;
		undoBag();
		undo();
		used = null;
		return TransferResult.Unavailable;
	}

	/// <summary>null : refusé, rien n'a changé. Les objets au sol ne survivent pas à un redémarrage.</summary>
	public WorldDrop Drop( long player, InventoryArea area, int slot, int quantity, string itemId, double now, int revision = -1 )
	{
		if ( area == InventoryArea.Chest || !Allowed( player, now, out var session ) ) return null;
		var source = session.Inventory.Get( area );
		var data = source != null && slot >= 0 && slot < source.Slots.Length ? source.Slots[slot]?.Data : null;
		var type = _find( itemId );
		var undo = Snapshot( source );
		if ( type == null || session.Inventory.Remove( area, slot, quantity, itemId, revision ) != TransferResult.Ok ) return null;
		if ( !Persist( session, false ) ) { undo(); return null; }
		var drop = new WorldDrop( Guid.NewGuid(), type, quantity, now + DropLifetime, data );
		_drops.Add( drop.Id, drop );
		return drop;
	}

	public TransferResult Pickup( long player, Guid dropId, double now )
	{
		if ( !Allowed( player, now, out var session ) || !_drops.TryGetValue( dropId, out var drop ) )
			return TransferResult.Unavailable;
		if ( now >= drop.ExpiresAt )
		{
			_drops.Remove( dropId );
			return TransferResult.Unavailable;
		}
		if ( !_inRange( player, dropId ) ) return TransferResult.Unavailable;
		var inventory = session.Inventory;
		var result = TransferService.FindDestination( drop.Type, drop.Quantity, drop.Data, out var destination,
			inventory.Get( InventoryArea.Pocket ), inventory.Get( InventoryArea.Backpack ), inventory.Get( InventoryArea.Hands ) );
		if ( result != TransferResult.Ok ) return result;
		var undo = Snapshot( destination );
		destination.Add( drop.Type, drop.Quantity, drop.Data );
		if ( !Persist( session, false ) ) { undo(); return TransferResult.Unavailable; }
		_drops.Remove( dropId );
		return result;
	}
}
