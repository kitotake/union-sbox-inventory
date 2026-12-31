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

/// <summary>Objet vu par un fournisseur mais qui ne peut pas entrer dans l'inventaire.</summary>
public sealed record IncompatibleItem( string LocalId, string Label, string Reason );

/// <summary>Facultatif : un fournisseur peut déclarer ce qu'il écarte et ce qu'il complète par défaut.</summary>
public interface IItemDiagnostics
{
	IEnumerable<IncompatibleItem> Incompatible { get; }
	/// <summary>Avertissement propre à un objet (poids par défaut...), ou null.</summary>
	string Warning( string localId ) => null;
	/// <summary>false : seul un poids saisi pour cet objet précis l'active, jamais le poids par défaut.</summary>
	bool AcceptsDefaultWeight( string localId ) => true;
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

	public IInventoryItemProvider Get( string providerId ) =>
		providerId != null && _providers.TryGetValue( providerId, out var provider ) ? provider : null;

	/// <summary>Complète les objets externes avec les valeurs fournies par l'exploitant.</summary>
	public ItemOverrides Overrides { get; set; }

	public Dictionary<string, ItemType> Build( Action<string> report, ItemRegistryReport details = null )
	{
		var result = new Dictionary<string, ItemType>( StringComparer.Ordinal );
		foreach ( var (providerId, provider) in _providers.OrderBy( x => x.Key, StringComparer.Ordinal ) )
		{
			var source = providerId.Length == 0 ? "union" : providerId;
			void Report( string message )
			{
				details?.Errors.Add( $"[{source}] {message}" );
				report( message );
			}

			List<ItemType> items;
			try { items = provider.GetItems( Report ).ToList(); }
			catch ( Exception e )
			{
				Report( $"Fournisseur '{providerId}' ignoré : {e.Message}" );
				continue;
			}

			var named = new List<ItemType>();
			var sourceLabels = new Dictionary<string, string>( StringComparer.Ordinal );
			foreach ( var item in items )
			{
				if ( item == null || string.IsNullOrWhiteSpace( item.Id ) ) { Report( $"Objet sans Id ({providerId})." ); continue; }
				if ( providerId.Length == 0 && item.Id.Contains( ':' ) ) { Report( $"Id Union réservé aux fournisseurs externes : {item.Id}." ); continue; }
				if ( providerId.Length == 0 ) named.Add( item );
				else
				{
					var full = item with { Id = $"{providerId}:{item.Id}" };
					sourceLabels.TryAdd( full.Id, full.Label );
					bool acceptsDefault = (provider as IItemDiagnostics)?.AcceptsDefaultWeight( item.Id ) ?? true;
					named.Add( Overrides?.Apply( full, acceptsDefault ) ?? full );
				}
			}
			var catalog = ItemCatalog.Build( named, Report );
			foreach ( var (id, type) in catalog )
				result.Add( id, type );
			details?.Add( source, provider as IItemDiagnostics, named, catalog, sourceLabels );
		}
		return result;
	}
}
