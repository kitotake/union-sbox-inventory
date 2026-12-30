using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using UnionInventory;

static class BridgeTests
{
	static int _failed;

	static void Check( bool ok, string name )
	{
		Console.WriteLine( $"{(ok ? "OK  " : "FAIL")} passerelle/sacs : {name}" );
		if ( !ok ) _failed++;
	}

	sealed class Provider( string id, params ItemType[] items ) : IInventoryItemProvider
	{
		public string ProviderId => id;
		public IEnumerable<ItemType> GetItems( Action<string> report ) => items;
	}

	sealed class Broken : IInventoryItemProvider
	{
		public string ProviderId => "broken";
		public IEnumerable<ItemType> GetItems( Action<string> report ) => throw new InvalidOperationException( "panne" );
	}

	static ItemType Item( string id, int stack = 10, int weight = 10 ) => new( id, id, stack, weight );

	public static int Run()
	{
		var reports = new List<string>();
		var registry = new ItemAdapterRegistry();
		registry.Register( new Provider( "", Item( "water" ), Item( "bad:id" ) ) );
		registry.Register( new Provider( "addon", Item( "water" ), Item( "twice" ), Item( "twice" ), Item( "incomplete", 0 ), null ) );
		registry.Register( new Broken() );
		Check( !registry.Register( new Provider( "addon" ) ) && !registry.Register( new Provider( "a:b" ) ), "fournisseur en double ou préfixe invalide refusé" );
		var catalog = registry.Build( reports.Add );
		Check( catalog.ContainsKey( "water" ) && catalog.ContainsKey( "addon:water" ), "objets Union et externes sans collision" );
		Check( !catalog.ContainsKey( "addon:twice" ) && !catalog.ContainsKey( "addon:incomplete" ) && !catalog.ContainsKey( "bad:id" ) && reports.Count >= 5,
			"doublons, données incomplètes et fournisseur en panne signalés" );

		var tool = Item( "addon:tool", 5 );
		var box = new Container( 3, 1000 );
		box.Add( tool, 1, "A" );
		box.Add( tool, 1, "B" );
		Check( box.Slots[0].Data == "A" && box.Slots[1].Data == "B", "états différents non empilés" );
		TransferService.Move( box, 0, box, 1, 1, tool.Id );
		Check( box.Slots[0].Data == "B" && box.Slots[1].Data == "A", "états différents échangés, pas fusionnés" );
		var chest = new Container( 2, 1000 );
		Check( TransferService.Move( box, 0, chest, 0, 1, tool.Id ) == TransferResult.Ok && chest.Slots[0].Data == "B", "transfert vers stockage avec état" );

		ItemType Find( string id ) => catalog.TryGetValue( id, out var t ) ? t : null;
		var water = catalog["water"];
		var inv = new PlayerInventory();
		inv.SetBackpackOwned( true );
		inv.SetBackpackEquipped( true );
		inv.Give( water, 7, InventoryArea.Backpack );
		var basic = inv.Bag.InstanceId;
		int revision = inv.Bag.Content.Revision( 0 );
		Check( inv.Bag.Replace( inv.Bag.Find( "improved" ) ) == TransferResult.Ok && inv.Bag.Content.Slots.Length == 12
			&& inv.Bag.Content.Slots[0].Quantity == 7 && inv.Bag.InstanceId != basic && inv.Bag.Content.Revision( 0 ) > revision,
			"changement de sac sans perte" );
		for ( int i = 0; i < 7; i++ ) inv.Bag.Content.Add( Item( $"x{i}", 1 ), 1 );
		Check( inv.Bag.CheckReplace( inv.Bag.Find( "basic" ) ) == TransferResult.StackFull && inv.Bag.Content.Slots.Length == 12, "réduction refusée si le contenu ne rentre pas" );

		var lost = inv.Bag.Lose();
		Check( lost?.Count == 8 && !inv.BackpackOwned && inv.Bag.Content.Slots.Length == 6 && inv.Bag.IsEmpty, "sac amélioré perdable, contenu rendu au gamemode" );
		inv.Bag.Replace( inv.Bag.Find( "premium" ) );
		inv.Give( water, 3, InventoryArea.Backpack );
		Check( inv.Bag.Lose() == null && !inv.SetBackpackOwned( false ) && inv.Get( InventoryArea.Backpack ).Slots[0].Quantity == 3, "sac premium et contenu protégés" );
		Check( inv.Bag.CheckReplace( inv.Bag.Find( "improved" ) ) == TransferResult.Unavailable, "premium non remplaçable par un sac perdable" );

		inv.Give( tool, 1 );
		inv.Get( InventoryArea.Hands ).Add( tool, 1, "{état}" );
		inv.Bag.Owner = Guid.NewGuid();
		catalog["addon:tool"] = tool;
		var data = JsonSerializer.Deserialize<CharacterInventoryData>( JsonSerializer.Serialize( inv.Capture() ) );
		Check( PlayerInventory.TryRestore( data, Find, out var copy, out _ ) && copy.Bag.Definition.Id == "premium"
			&& copy.Bag.InstanceId == inv.Bag.InstanceId && copy.Bag.Owner == inv.Bag.Owner
			&& copy.Get( InventoryArea.Hands ).Slots[0].Data == "{état}", "sauvegarde version 2 aller-retour" );
		catalog.Remove( "addon:tool" );
		Check( PlayerInventory.TryRestore( data, Find, out var missing, out _ )
			&& missing.Get( InventoryArea.Hands ).Slots[0] is { Data: "{état}" } kept && !kept.Type.Usable
			&& missing.Capture().Hands[0].Id == "addon:tool", "extension absente : objet et état conservés" );

		var old = new PlayerInventory();
		old.SetBackpackOwned( true );
		old.SetBackpackEquipped( true );
		old.Give( water, 4, InventoryArea.Backpack );
		var v1 = old.Capture();
		v1.Version = 1; v1.BackpackTier = null; v1.BackpackInstanceId = Guid.Empty;
		Check( PlayerInventory.TryRestore( v1, Find, out var migrated, out _ ) && migrated.Bag.Definition.Id == "basic"
			&& migrated.Get( InventoryArea.Backpack ).Slots[0].Quantity == 4 && migrated.Capture().Version == 2, "migration d'une sauvegarde version 1" );
		data.BackpackTier = "inconnu";
		Check( !PlayerInventory.TryRestore( data, Find, out _, out _ ), "modèle de sac inconnu refusé" );
		return _failed;
	}
}
