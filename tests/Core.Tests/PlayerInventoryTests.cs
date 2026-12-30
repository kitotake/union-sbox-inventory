using System;
using System.Text.Json;
using UnionInventory;

static class PlayerInventoryTests
{
	static int _failed;
	static readonly ItemType Water = new( "water", "Eau", 10, 500, Usable: true );
	static readonly ItemType Keys = new( "keys", "Clés", 1, 100, Usable: true, ConsumeOnUse: false );
	static readonly ItemType Bag = new( "backpack", "Sac", 1, 1000, Usable: true, EquipsBackpack: true );
	static ItemType Find( string id ) => id == "water" ? Water : id == "keys" ? Keys : id == "backpack" ? Bag : null;

	static void Check( bool ok, string name )
	{
		Console.WriteLine( $"{(ok ? "OK  " : "FAIL")} {name}" );
		if ( !ok ) _failed++;
	}

	public static int Run()
	{
		var inv = new PlayerInventory();
		Check( inv.Give( Water, 8 ) == TransferResult.Ok && inv.Get( InventoryArea.Pocket ).Slots[0].Quantity == 8, "ajout en poche" );
		Check( inv.Move( InventoryArea.Pocket, 0, InventoryArea.Hands, 2, 3, "water" ).Moved == 3, "séparation poche vers main" );
		Check( inv.Move( InventoryArea.Hands, 2, InventoryArea.Pocket, 0, 3, "water" ).Result == TransferResult.Ok
			&& inv.Get( InventoryArea.Pocket ).Slots[0].Quantity == 8, "fusion" );
		int old = inv.Get( InventoryArea.Pocket ).Revision( 0 ) - 1;
		Check( inv.Move( InventoryArea.Pocket, 0, InventoryArea.Hands, 0, 1, "water", old ).Result == TransferResult.Changed, "révision périmée refusée" );
		Check( inv.Move( InventoryArea.Pocket, 0, InventoryArea.Hands, 0, 99, "water" ).Result == TransferResult.InvalidQuantity, "quantité falsifiée refusée" );
		Check( inv.Remove( InventoryArea.Pocket, 0, 2, "water" ) == TransferResult.Ok && inv.Get( InventoryArea.Pocket ).Slots[0].Quantity == 6, "suppression" );
		Check( inv.Get( InventoryArea.Backpack ) == null && inv.Get( InventoryArea.Chest ) == null, "sac absent et coffre inaccessibles" );

		inv.Give( Bag, 1 );
		Check( inv.Use( InventoryArea.Pocket, 1, "backpack", out _ ) == TransferResult.Ok && inv.BackpackEquipped, "équipement du sac" );
		inv.Move( InventoryArea.Pocket, 0, InventoryArea.Backpack, 0, 6, "water" );
		Check( !inv.SetBackpackEquipped( false ) && !inv.SetBackpackOwned( false ) && inv.BackpackEquipped, "retrait d'un sac plein refusé" );
		Check( inv.Use( InventoryArea.Backpack, 0, "water", out var used ) == TransferResult.Ok && used == Water
			&& inv.Get( InventoryArea.Backpack ).Slots[0].Quantity == 5, "consommation" );
		inv.Give( Keys, 1, InventoryArea.Hands );
		Check( inv.Use( InventoryArea.Hands, 0, "keys", out _ ) == TransferResult.Ok && inv.Get( InventoryArea.Hands ).Slots[0] != null, "objet non consommable conservé" );
		Check( inv.Select( 8 ) && !inv.Select( 9 ) && !inv.Select( -1 ) && inv.SelectedHand == 8, "sélection bornée" );

		var data = JsonSerializer.Deserialize<CharacterInventoryData>( JsonSerializer.Serialize( inv.Capture() ) );
		Check( PlayerInventory.TryRestore( data, Find, out var copy, out _ ) && copy.SelectedHand == 8 && copy.BackpackEquipped
			&& copy.Get( InventoryArea.Backpack ).Slots[0].Quantity == 5 && copy.Get( InventoryArea.Hands ).Slots[0].Type == Keys, "sauvegarde et rechargement" );
		data.Backpack[0].Quantity = 999;
		Check( !PlayerInventory.TryRestore( data, Find, out var bad, out var error ) && bad == null && error != null, "sauvegarde invalide refusée" );
		data.Backpack[0].Quantity = 5; data.BackpackEquipped = false;
		Check( !PlayerInventory.TryRestore( data, Find, out _, out _ ), "sac rangé avec contenu refusé" );
		Check( !PlayerInventory.TryRestore( null, Find, out _, out _ ), "sauvegarde absente refusée" );
		return _failed;
	}
}
