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
			var problems = Problems( item );
			if ( problems.Count > 0 )
			{
				// Un poids manquant seul est un réglage à faire, compté par le rapport : pas une erreur par objet.
				if ( problems.Count > 1 || item.Weight >= 0 )
					report( $"Objet {item.Id} invalide, à compléter : {string.Join( ", ", problems )}." );
				catalog.Remove( entry.Key );
			}
		}
		return catalog;
	}

	/// <summary>Ce qui empêche un objet d'entrer dans le catalogue. Liste vide : il est utilisable.</summary>
	public static List<string> Problems( ItemType item )
	{
		var problems = new List<string>();
		if ( string.IsNullOrWhiteSpace( item.Label ) ) problems.Add( "nom (Label) absent" );
		if ( item.MaxStack <= 0 ) problems.Add( "quantité maximale (MaxStack) absente" );
		if ( item.Weight < 0 ) problems.Add( "poids non défini" );
		if ( item.EquipsBackpack && ( !item.Usable || item.MaxStack != 1 ) ) problems.Add( "un sac doit être utilisable et non empilable" );
		return problems;
	}
}
