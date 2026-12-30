using System;
using System.Collections.Generic;

namespace UnionInventory;

/// <summary>Validation des données de jeu avant leur utilisation dans les conteneurs.</summary>
public static class ItemCatalog
{
	public static Dictionary<string, ItemType> Build( IEnumerable<ItemType> items, Action<string> report )
	{
		var catalog = new Dictionary<string, ItemType>( StringComparer.Ordinal );
		var duplicates = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var item in items )
		{
			if ( item == null ) { report( "Définition d'objet absente." ); continue; }
			if ( string.IsNullOrWhiteSpace( item.Id ) ) { report( "Objet sans Id." ); continue; }
			if ( duplicates.Contains( item.Id ) ) continue;
			if ( catalog.Remove( item.Id ) )
			{
				duplicates.Add( item.Id );
				report( $"Id d'objet en double : {item.Id}." );
				continue;
			}
			// Réserver aussi les identifiants invalides pour détecter les doublons.
			catalog.Add( item.Id, item );
		}
		foreach ( var entry in new List<KeyValuePair<string, ItemType>>( catalog ) )
		{
			var item = entry.Value;
			if ( string.IsNullOrWhiteSpace( item.Label ) || item.MaxStack <= 0 || item.Weight < 0 ||
				( item.EquipsBackpack && ( !item.Usable || item.MaxStack != 1 ) ) )
			{
				report( $"Objet {item.Id} invalide : Label requis, MaxStack > 0, Weight >= 0 et sac utilisable non empilable." );
				catalog.Remove( entry.Key );
			}
		}
		return catalog;
	}
}
