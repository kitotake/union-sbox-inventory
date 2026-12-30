using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnionInventory;

static class InventoryServerTests
{
	static int _failed;
	static readonly ItemType Water = new( "water", "Eau", 10, 500, Usable: true );
	static ItemType Find( string id ) => id == "water" ? Water : null;

	sealed class Store : IInventoryStore
	{
		readonly Dictionary<Guid, string> _data = new();
		public bool Fail;
		static string Json<T>( T value ) => JsonSerializer.Serialize( value );
		T Read<T>( Guid id ) where T : class => _data.TryGetValue( id, out var j ) ? JsonSerializer.Deserialize<T>( j ) : null;
		public bool TryLoad( Guid id, out CharacterInventoryData data ) { data = Read<CharacterInventoryData>( id ); return !Fail; }
		public bool TryLoadChest( Guid id, out ChestInventoryData data ) { data = Read<ChestInventoryData>( id ); return !Fail; }
		public bool Save( Guid id, CharacterInventoryData data ) { if ( Fail ) return false; _data[id] = Json( data ); return true; }
		public bool SaveWithChest( Guid id, CharacterInventoryData data, Guid chest, ChestInventoryData chestData )
		{ if ( Fail ) return false; _data[id] = Json( data ); _data[chest] = Json( chestData ); return true; }
	}

	static void Check( bool ok, string name )
	{
		Console.WriteLine( $"{(ok ? "OK  " : "FAIL")} serveur : {name}" );
		if ( !ok ) _failed++;
	}

	public static int Run()
	{
		var store = new Store();
		bool near = true;
		var server = new InventoryServer( store, Find, ( _, _ ) => near );
		Guid alice = Guid.NewGuid(), bob = Guid.NewGuid(), second = Guid.NewGuid(), box = Guid.NewGuid();
		double now = 100;
		double T() => now += 1;
		Container Pocket( long p ) => server.Inventory( p ).Get( InventoryArea.Pocket );
		int Qty( Container c ) => c.Slots.Sum( s => s?.Quantity ?? 0 );

		Check( server.Join( 1, alice ) && server.Join( 2, bob ), "création des inventaires" );
		Check( !server.Join( 3, alice ), "personnage déjà connecté refusé" );
		server.Inventory( 1 ).Give( Water, 8 );
		Check( server.RegisterChest( box, 24, 50000, p => p != 9 ) && !server.RegisterChest( box, 24, 50000, _ => true ), "coffre unique" );
		Check( server.Move( 1, InventoryArea.Pocket, 0, InventoryArea.Chest, 0, 8, "water", T() ).Result == TransferResult.Closed, "coffre non ouvert inaccessible" );
		Check( server.Open( 1, box, T() ) && server.Open( 2, box, T() ), "ouverture à deux joueurs" );
		Check( server.Move( 1, InventoryArea.Pocket, 0, InventoryArea.Chest, 0, 8, "water", T() ).Moved == 8, "transfert vers coffre" );
		int revision = server.Chest( box ).Revision( 0 );
		var first = server.Move( 1, InventoryArea.Chest, 0, InventoryArea.Pocket, 0, 8, "water", T(), revision );
		var late = server.Move( 2, InventoryArea.Chest, 0, InventoryArea.Pocket, 0, 8, "water", T(), revision );
		Check( first.Moved == 8 && late.Result == TransferResult.Changed && Qty( Pocket( 1 ) ) + Qty( Pocket( 2 ) ) == 8, "pas de duplication entre deux joueurs" );
		near = false;
		Check( server.Move( 1, InventoryArea.Pocket, 0, InventoryArea.Chest, 0, 1, "water", T() ).Result == TransferResult.Closed, "distance revérifiée" );
		near = true;

		var drop = server.Drop( 1, InventoryArea.Pocket, 0, 3, "water", T() );
		Check( drop != null && Qty( Pocket( 1 ) ) == 5, "dépôt au sol" );
		Check( server.Drop( 1, InventoryArea.Pocket, 0, 99, "water", T() ) == null && Qty( Pocket( 1 ) ) == 5, "quantité falsifiée au dépôt" );
		Check( server.Pickup( 2, drop.Id, T() ) == TransferResult.Ok && server.Pickup( 1, drop.Id, T() ) == TransferResult.Unavailable && Qty( Pocket( 2 ) ) == 3, "ramassage unique" );
		var old = server.Drop( 1, InventoryArea.Pocket, 0, 1, "water", T() );
		now += 301;
		Check( server.Pickup( 2, old.Id, T() ) == TransferResult.Unavailable, "expiration" );

		Check( server.Leave( 1 ) && server.Inventory( 1 ) == null && server.Join( 1, alice ) && Qty( Pocket( 1 ) ) == 4, "déconnexion puis reconnexion" );
		Check( server.Leave( 1 ) && server.Join( 1, second ) && Qty( Pocket( 1 ) ) == 0 && server.Leave( 1 ) && server.Join( 1, alice ) && Qty( Pocket( 1 ) ) == 4, "changement de personnage" );
		var restarted = new InventoryServer( store, Find, ( _, _ ) => true );
		Check( restarted.Join( 1, alice ) && restarted.RegisterChest( box, 24, 50000, _ => true ) && Qty( restarted.Inventory( 1 ).Get( InventoryArea.Pocket ) ) == 4, "redémarrage serveur" );

		store.Fail = true;
		server.Inventory( 1 ).Give( Water, 2 );
		Check( !server.Join( 4, Guid.NewGuid() ), "lecture en échec : connexion refusée" );
		Check( !server.Leave( 1 ) && server.Join( 5, alice ) && Qty( Pocket( 5 ) ) == 6, "écriture en échec : inventaire gardé en mémoire" );
		store.Fail = false;

		var s2 = new Store();
		var srv = new InventoryServer( s2, Find, ( _, _ ) => true );
		Guid carol = Guid.NewGuid(), safe = Guid.NewGuid();
		srv.Join( 1, carol ); srv.RegisterChest( safe, 4, 50000, _ => true ); srv.Inventory( 1 ).Give( Water, 4 );
		srv.Open( 1, safe, 1 );
		srv.Move( 1, InventoryArea.Pocket, 0, InventoryArea.Chest, 0, 4, "water", 2 );
		s2.Fail = true;
		var failed = srv.Move( 1, InventoryArea.Chest, 0, InventoryArea.Pocket, 0, 4, "water", 3 );
		Check( failed.Result == TransferResult.Unavailable && Qty( srv.Chest( safe ) ) == 4, "écriture en échec : transfert annulé" );
		Check( srv.Drop( 1, InventoryArea.Pocket, 0, 1, "water", 4 ) == null, "écriture en échec : dépôt annulé" );
		s2.Fail = false;
		srv.Leave( 1 );
		var after = new InventoryServer( s2, Find, ( _, _ ) => true );
		after.Join( 1, carol ); after.RegisterChest( safe, 4, 50000, _ => true );
		Check( Qty( after.Inventory( 1 ).Get( InventoryArea.Pocket ) ) + Qty( after.Chest( safe ) ) == 4, "pas de duplication après échec et redémarrage" );

		Check( Enumerable.Range( 0, 100 ).Count( i => server.Select( 2, i % 9, 1000 ) ) == 10, "anti-spam" );
		return _failed;
	}
}
