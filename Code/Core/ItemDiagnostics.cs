using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace UnionInventory;

/// <summary>Valeurs saisies par l'exploitant pour ce qu'une source externe ne fournit pas.</summary>
public sealed class ItemOverride
{
	/// <summary>Nom rappelé dans le fichier pour s'y retrouver ; jamais appliqué.</summary>
	public string Name { get; set; }
	public int? Weight { get; set; }
	/// <summary>Nom affiché au joueur. L'identifiant ne change pas.</summary>
	public string DisplayName { get; set; }
	/// <summary>false interdit ; true ne permet pas ce que la source interdit.</summary>
	public bool? CanDrop { get; set; }
	public bool? CanStore { get; set; }
}

public sealed class ItemOverrides
{
	/// <summary>Poids appliqué aux objets externes qui n'en ont pas. null : ils restent refusés.</summary>
	public int? DefaultWeight { get; set; }
	public Dictionary<string, ItemOverride> Items { get; set; } = new();
	/// <summary>DXRP : true laisse au prisonnier les équipements rangés au lieu de les poser au lieu d'arrestation.</summary>
	public bool KeepEquipmentOnArrest { get; set; }

	public ItemType Apply( ItemType item, bool acceptsDefault = true )
	{
		ItemOverride entry = null;
		Items?.TryGetValue( item.Id, out entry );
		if ( entry != null )
			item = item with
			{
				Label = string.IsNullOrWhiteSpace( entry.DisplayName ) ? item.Label : entry.DisplayName,
				CanDrop = item.CanDrop && entry.CanDrop != false,
				CanStore = item.CanStore && entry.CanStore != false
			};
		if ( entry?.Weight is >= 0 )
			return item with { Weight = entry.Weight.Value };
		return acceptsDefault && item.Weight < 0 && DefaultWeight is >= 0 ? item with { Weight = DefaultWeight.Value } : item;
	}

	/// <summary>Ajoute une ligne à compléter par objet sans poids, sans toucher aux saisies existantes.</summary>
	public bool AddMissing( ItemRegistryReport report )
	{
		Items ??= new();
		bool changed = false;
		foreach ( var entry in report.Entries.Where( x => x.MissingWeight ) )
			changed |= Items.TryAdd( entry.Id, new ItemOverride { Name = entry.Label } );
		return changed;
	}
}

public sealed record ItemReportEntry( string Source, string Id, string Label, bool Registered,
	bool MissingIcon, bool MissingWeight, string Note )
{
	/// <summary>Nom donné par la source, avant tout nom personnalisé.</summary>
	public string SourceLabel { get; init; } = Label;
}

/// <summary>État du catalogue : ce qui est enregistré, ce qui ne l'est pas et pourquoi.</summary>
public sealed class ItemRegistryReport
{
	public List<ItemReportEntry> Entries { get; } = new();
	public List<string> Errors { get; } = new();
	public List<string> Duplicates { get; } = new();

	public int Total => Entries.Count;
	public int Registered => Entries.Count( x => x.Registered );
	public int Incompatible => Entries.Count( x => !x.Registered );
	public int WithoutIcon => Entries.Count( x => x.MissingIcon );
	public int WithoutWeight => Entries.Count( x => x.MissingWeight );

	internal void Add( string source, IItemDiagnostics diagnostics, List<ItemType> items, Dictionary<string, ItemType> catalog,
		Dictionary<string, string> sourceLabels = null )
	{
		foreach ( var group in items.GroupBy( x => x.Id, StringComparer.Ordinal ) )
		{
			var item = group.First();
			bool duplicate = group.Count() > 1;
			if ( duplicate ) Duplicates.Add( item.Id );
			bool registered = catalog.ContainsKey( item.Id );
			var local = source == "union" ? item.Id : item.Id.Substring( source.Length + 1 );
			var note = duplicate ? "identifiant en double"
				: string.Join( " ; ", ItemCatalog.Problems( item ).Append( diagnostics?.Warning( local ) )
					.Where( x => !string.IsNullOrEmpty( x ) ) );
			Entries.Add( new( source, item.Id, item.Label, registered,
				string.IsNullOrWhiteSpace( item.IconPath ), item.Weight < 0, note )
				{ SourceLabel = sourceLabels?.GetValueOrDefault( item.Id ) ?? item.Label } );
		}
		foreach ( var item in diagnostics?.Incompatible ?? Enumerable.Empty<IncompatibleItem>() )
			Entries.Add( new( source, $"{source}:{item.LocalId}", item.Label, false, false, false, item.Reason ) );
	}

	public string ToMarkdown()
	{
		var text = new StringBuilder();
		text.Append( "# Rapport des objets Union Inventory\n\n" );
		text.Append( $"Détectés : {Total} · enregistrés : {Registered} · incompatibles : {Incompatible} · " );
		text.Append( $"sans icône : {WithoutIcon} · sans poids : {WithoutWeight} · doublons : {Duplicates.Count} · erreurs : {Errors.Count}\n\n" );
		text.Append( "| Source | Id | Nom | État | Icône | Remarque |\n| --- | --- | --- | --- | --- | --- |\n" );
		static string Cell( string s ) => (s ?? "").Replace( "|", "/" ).Replace( "\n", " " ).Replace( "\r", "" );
		foreach ( var e in Entries.OrderBy( x => x.Source, StringComparer.Ordinal ).ThenBy( x => x.Id, StringComparer.Ordinal ) )
			text.Append( $"| {e.Source} | {Cell( e.Id )} | {Cell( e.Label )} | {(e.Registered ? "enregistré" : "incompatible")} | {(e.MissingIcon ? "manquante" : "")} | {Cell( e.Note )} |\n" );
		if ( Errors.Count > 0 )
		{
			text.Append( "\n## Erreurs d'enregistrement\n\n" );
			foreach ( var error in Errors ) text.Append( $"- {Cell( error )}\n" );
		}
		return text.ToString();
	}
}
