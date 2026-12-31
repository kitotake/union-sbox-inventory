using System;
using UnionInventory;

static class WeightTests
{
	static int _failed;

	static void Check( bool ok, string name )
	{
		Console.WriteLine( $"{(ok ? "OK  " : "FAIL")} poids : {name}" );
		if ( !ok ) _failed++;
	}

	static readonly ItemType Kg = new( "kg", "Kilo", 30, 1000 );
	static readonly ItemType Half = new( "half", "Demi", 30, 500 );

	static PlayerInventory Make( int hands, int pocket )
	{
		var inv = new PlayerInventory();
		if ( hands > 0 ) inv.Give( Kg, hands, InventoryArea.Hands );
		if ( pocket > 0 ) inv.Give( Kg, pocket );
		return inv;
	}

	public static int Run()
	{
		Check( Make( 12, 0 ).Give( Kg, 8 ) == TransferResult.Ok, "12 kg en mains + 8 kg en poches accepté" );
		Check( Make( 12, 0 ).Give( Kg, 9 ) == TransferResult.TooHeavy, "12 kg + 9 kg refusé" );
		var full = Make( 0, 20 );
		Check( full.Move( InventoryArea.Pocket, 0, InventoryArea.Hands, 0, 20, "kg" ).Result == TransferResult.Ok, "20 kg transférés vers les mains" );
		Check( Make( 0, 20 ).Give( Kg, 1, InventoryArea.Hands ) == TransferResult.TooHeavy, "20 kg en poches, ajout en mains refusé" );
		var bag = Make( 0, 20 );
		bag.SetBackpackOwned( true );
		bag.SetBackpackEquipped( true );
		Check( bag.Give( Kg, 15, InventoryArea.Backpack ) == TransferResult.Ok, "15 kg dans le sac en plus des 20 kg" );
		Check( bag.Move( InventoryArea.Backpack, 0, InventoryArea.Hands, 0, 1, "kg" ).Result == TransferResult.TooHeavy, "sac vers mains pleines refusé" );

		var data = Make( 0, 20 ).Capture();
		data.Hands[0] = new SavedStack { Id = "kg", Quantity = 5 };
		bool loaded = PlayerInventory.TryRestore( data, _ => Kg, out var old, out _ );
		Check( loaded && old.Get( InventoryArea.Hands ).Load == 25000, "ancienne sauvegarde à 25 kg chargée sans perte" );
		if ( !loaded ) return _failed;
		Check( old.Give( Kg, 1 ) == TransferResult.TooHeavy, "en surcharge, ajout refusé" );
		Check( old.Move( InventoryArea.Hands, 0, InventoryArea.Pocket, 1, 5, "kg" ).Result == TransferResult.Ok, "en surcharge, rangement interne permis" );
		old.SetBackpackOwned( true );
		old.SetBackpackEquipped( true );
		old.Give( Half, 1, InventoryArea.Backpack );
		Check( old.Move( InventoryArea.Pocket, 1, InventoryArea.Backpack, 0, 5, "kg" ).Result == TransferResult.Ok
			&& old.Get( InventoryArea.Hands ).Load == 20500, "en surcharge, échange contre plus léger permis" );
		return _failed;
	}
}
