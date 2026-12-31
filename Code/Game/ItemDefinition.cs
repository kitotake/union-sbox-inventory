using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace UnionInventory;

[AssetType( Name = "Objet d'inventaire", Extension = "item", Category = "Inventory" )]
public sealed class ItemDefinition : GameResource
{
	[Property] public string Id { get; set; }
	[Property] public string Label { get; set; }
	[Property] public string Description { get; set; }
	[Property] public string IconPath { get; set; }
	[Property] public string Category { get; set; } = "Objet";
	[Property] public int MaxStack { get; set; } = 10;
	/// <summary>Poids en grammes.</summary>
	[Property] public int Weight { get; set; } = 100;
	[Property] public bool Usable { get; set; }
	[Property] public bool CanSplit { get; set; } = true;
	[Property] public bool EquipsBackpack { get; set; }
	/// <summary>Modèle de sac équipé par cet objet : basic, improved ou premium.</summary>
	[Property] public string BackpackTier { get; set; } = "basic";
	[Property] public bool ConsumeOnUse { get; set; } = true;
	[Property] public bool CanDrop { get; set; } = true;
	/// <summary>Peut être placé dans un coffre.</summary>
	[Property] public bool CanStore { get; set; } = true;
	/// <summary>Prix d'achat indicatif ; -1 : non défini.</summary>
	[Property] public int BuyPrice { get; set; } = -1;
	/// <summary>Prix de vente indicatif ; -1 : non défini.</summary>
	[Property] public int SellPrice { get; set; } = -1;
	[Property] public Model WorldModel { get; set; }
	[Property] public GameObject DropPrefab { get; set; }

	public ItemType ToType() => new( Id, Label, MaxStack, Weight, Usable,
		Description ?? "", IconPath ?? "", Category ?? "Objet", CanSplit, EquipsBackpack, ConsumeOnUse, BackpackTier ?? "basic",
		BuyPrice >= 0 ? BuyPrice : null, SellPrice >= 0 ? SellPrice : null, CanDrop, CanStore );

	static Dictionary<string, ItemDefinition> _definitions;

	/// <summary>Recharge et contrôle les ressources d'objets disponibles.</summary>
	public static void ValidateCatalog()
	{
		var resources = ResourceLibrary.GetAll<ItemDefinition>().ToArray();
		var types = ItemCatalog.Build( resources.Select( x => x.ToType() ), message => Log.Error( $"[inventory] {message}" ) );
		_definitions = new Dictionary<string, ItemDefinition>();
		foreach ( var resource in resources )
			if ( resource.Id != null && types.ContainsKey( resource.Id ) ) _definitions.Add( resource.Id, resource );
		UnionItems.Refresh();
	}

	public static ItemDefinition Find( string id )
	{
		EnsureCatalog();
		return id != null && _definitions.TryGetValue( id, out var item ) ? item : null;
	}
	public static void EnsureCatalog() { if ( _definitions == null ) ValidateCatalog(); }

	public bool IsCatalogued => Find( Id ) == this;
}
