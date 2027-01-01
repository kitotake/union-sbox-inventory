using Sandbox.UI;

namespace UnionInventory;

/// <summary>Infobulle d'un objet : nom, description et poids.</summary>
public static class ItemTooltip
{
	// Rattachée au menu, et non à la racine de l'écran, pour recevoir sa feuille de style.
	public static Panel Build( InventoryPanel menu, SlotView item )
	{
		if ( item == null || menu?.Panel == null ) return null;
		var tip = new Panel();
		tip.AddClass( "item-tooltip" );
		tip.AddChild( new Label { Text = item.Label, Classes = "tooltip-name" } );
		if ( !string.IsNullOrEmpty( item.Category ) )
			tip.AddChild( new Label { Text = item.Category, Classes = "tooltip-category" } );
		if ( !string.IsNullOrEmpty( item.Description ) )
			tip.AddChild( new Label { Text = item.Description, Classes = "tooltip-text" } );
		Row( tip, "Poids unitaire", Weight( item.Weight ) );
		if ( item.Quantity > 1 ) Row( tip, $"Poids des {item.Quantity}", Weight( (long)item.Weight * item.Quantity ) );
		tip.Parent = menu.Panel;
		return tip;
	}

	static void Row( Panel tip, string name, string value )
	{
		var row = new Panel { Parent = tip };
		row.AddClass( "tooltip-row" );
		row.AddChild( new Label { Text = name, Classes = "tooltip-key" } );
		row.AddChild( new Label { Text = value, Classes = "tooltip-value" } );
	}

	static string Weight( long grams ) => grams >= 1000 ? $"{grams / 1000f:0.##} kg" : $"{grams} g";
}
