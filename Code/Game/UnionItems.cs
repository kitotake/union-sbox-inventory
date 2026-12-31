using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace UnionInventory;

/// <summary>Catalogue central. Les addons compatibles y ajoutent leur fournisseur avec Register.</summary>
public static class UnionItems
{
	static readonly ItemAdapterRegistry Registry = CreateRegistry();
	static Dictionary<string, ItemType> _catalog;

	static ItemAdapterRegistry CreateRegistry()
	{
		var registry = new ItemAdapterRegistry();
		registry.Register( new UnionResourceProvider() );
		registry.Register( new SandboxItemProvider() );
		return registry;
	}

	public static bool Register( IInventoryItemProvider provider )
	{
		var added = Registry.Register( provider );
		if ( added ) Refresh();
		return added;
	}

	public static bool Unregister( string providerId )
	{
		var removed = Registry.Unregister( providerId );
		if ( removed ) Refresh();
		return removed;
	}

	/// <summary>Comportement déclaré par le fournisseur de cet objet, ou null.</summary>
	public static IInventoryItemBehavior BehaviorFor( string itemId )
	{
		int split = itemId?.IndexOf( ':' ) ?? -1;
		return split > 0 ? Registry.Get( itemId.Substring( 0, split ) ) as IInventoryItemBehavior : null;
	}

	public const string OverridesPath = "union-inventory/item-overrides.json";

	public static ItemOverrides ReadOverrides( Action<string> report )
	{
		try
		{
			if ( !FileSystem.Data.FileExists( OverridesPath ) ) return new();
			return Json.Deserialize<ItemOverrides>( FileSystem.Data.ReadAllText( OverridesPath ) ) ?? new();
		}
		catch ( Exception e )
		{
			report( $"{OverridesPath} illisible, ignoré : {e.Message}" );
			return null;
		}
	}

	/// <summary>Reconstruit le catalogue et dit, objet par objet, ce qui a été retenu.</summary>
	public static ItemRegistryReport Inspect()
	{
		var report = new ItemRegistryReport();
		Registry.Overrides = ReadOverrides( report.Errors.Add );
		_catalog = Registry.Build( message => Log.Warning( $"[inventory] {message}" ), report );
		return report;
	}

	/// <summary>À appeler après le montage d'un package ou la modification de ressources.</summary>
	public static void Refresh() => _catalog = null;

	public static ItemType Find( string id )
	{
		if ( _catalog == null )
		{
			Registry.Overrides = ReadOverrides( message => Log.Warning( $"[inventory] {message}" ) );
			_catalog = Registry.Build( message => Log.Warning( $"[inventory] {message}" ) );
		}
		return id != null && _catalog.TryGetValue( id, out var type ) ? type : null;
	}

	sealed class UnionResourceProvider : IInventoryItemProvider
	{
		public string ProviderId => "";
		public IEnumerable<ItemType> GetItems( Action<string> report ) =>
			ResourceLibrary.GetAll<ItemDefinition>().Select( x => x.ToType() );
	}
}
