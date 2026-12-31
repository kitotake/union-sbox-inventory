using System;
using System.Collections.Generic;

namespace UnionInventory;

/// <summary>Objet connu du serveur. La clé du dictionnaire est son identifiant technique stable.</summary>
public sealed class ItemRegistryRecord
{
	public string Source { get; set; }
	public string SourceId { get; set; }
	/// <summary>Nom donné par la source. Le nom personnalisé est dans item-overrides.json.</summary>
	public string Label { get; set; }
}

/// <summary>Contenu de union-inventory/items.json.</summary>
public sealed class ItemRegistryDocument
{
	public const int CurrentVersion = 1;
	public int Version { get; set; } = CurrentVersion;
	public Dictionary<string, ItemRegistryRecord> Items { get; set; } = new();

	/// <summary>Ajoute les objets compatibles encore inconnus. Renvoie leur nombre.</summary>
	public int AddNew( ItemRegistryReport report )
	{
		int added = 0;
		foreach ( var entry in report.Entries )
		{
			if ( !entry.Registered ) continue;
			var sourceId = entry.Source == "union" ? entry.Id : entry.Id.Substring( entry.Source.Length + 1 );
			if ( Items.TryAdd( entry.Id, new() { Source = entry.Source, SourceId = sourceId, Label = entry.SourceLabel } ) )
				added++;
		}
		return added;
	}
}

public sealed record ScanResult( int Detected, int Known, int Added, int Incompatible, int WithoutWeight,
	int Duplicates, int Errors, string Error )
{
	public static ScanResult From( ItemRegistryReport report, int known, int added, string error ) => new(
		report.Total, known, added, report.Entries.FindAll( x => !x.Registered && !x.MissingWeight ).Count,
		report.WithoutWeight, report.Duplicates.Count, report.Errors.Count, error );

	public string Summary() =>
		$"Scan terminé : {Detected} détectés, {Known} déjà enregistrés, {Added} nouveaux, {Incompatible} incompatibles, " +
		$"{WithoutWeight} sans poids, {Duplicates} doublons, {Errors} erreurs.";
}
