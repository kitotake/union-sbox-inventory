using System;
using System.Collections.Generic;
using System.Linq;

namespace UnionInventory;

/// <summary>Source d'objets. Les Id renvoyés sont locaux au fournisseur.</summary>
public interface IInventoryItemProvider
{
	/// <summary>Préfixe stable ("sbox", "monaddon"). Vide uniquement pour les objets Union, dont les Id ne changent pas.</summary>
	string ProviderId { get; }
	IEnumerable<ItemType> GetItems( Action<string> report );
}

/// <summary>Registre des adaptateurs. Construit un catalogue sans collision entre fournisseurs.</summary>
public sealed class ItemAdapterRegistry
{
	readonly Dictionary<string, IInventoryItemProvider> _providers = new( StringComparer.Ordinal );

	public bool Register( IInventoryItemProvider provider )
	{
		var id = provider?.ProviderId;
		if ( id == null || id.Contains( ':' ) || _providers.ContainsKey( id ) ) return false;
		_providers.Add( id, provider );
		return true;
	}

	public bool Unregister( string providerId ) => providerId != null && _providers.Remove( providerId );

	public Dictionary<string, ItemType> Build( Action<string> report )
	{
		var result = new Dictionary<string, ItemType>( StringComparer.Ordinal );
		foreach ( var (providerId, provider) in _providers.OrderBy( x => x.Key, StringComparer.Ordinal ) )
		{
			List<ItemType> items;
			try { items = provider.GetItems( report ).ToList(); }
			catch ( Exception e )
			{
				report( $"Fournisseur '{providerId}' ignoré : {e.Message}" );
				continue;
			}

			var named = new List<ItemType>();
			foreach ( var item in items )
			{
				if ( item == null || string.IsNullOrWhiteSpace( item.Id ) ) { report( $"Objet sans Id ({providerId})." ); continue; }
				if ( providerId.Length == 0 && item.Id.Contains( ':' ) ) { report( $"Id Union réservé aux fournisseurs externes : {item.Id}." ); continue; }
				named.Add( providerId.Length == 0 ? item : item with { Id = $"{providerId}:{item.Id}" } );
			}
			foreach ( var (id, type) in ItemCatalog.Build( named, report ) )
				result.Add( id, type );
		}
		return result;
	}
}
