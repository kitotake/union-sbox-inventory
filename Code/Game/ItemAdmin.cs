using System;
using System.Linq;
using Sandbox;

namespace UnionInventory;

/// <summary>Commandes de diagnostic, réservées à l'hôte.</summary>
public static class ItemAdmin
{
	public const string ReportPath = "union-inventory/items-report.md";

	public const string RegistryPath = "union-inventory/items.json";

	/// <summary>
	/// Compare le catalogue à items.json et ajoute uniquement les nouveaux objets.
	/// Rien n'est retiré ni modifié ; un fichier illisible n'est jamais écrasé.
	/// </summary>
	public static ScanResult Scan()
	{
		var report = WriteReport();
		ItemRegistryDocument document = null;
		string previous = null, error = null;
		try
		{
			if ( !FileSystem.Data.FileExists( RegistryPath ) ) document = new();
			else
			{
				previous = FileSystem.Data.ReadAllText( RegistryPath );
				document = Json.Deserialize<ItemRegistryDocument>( previous );
			}
			if ( document?.Items == null || document.Version != ItemRegistryDocument.CurrentVersion )
				error = $"{RegistryPath} : contenu ou version non reconnus, fichier laissé intact";
		}
		catch ( Exception e ) { error = $"{RegistryPath} illisible, laissé intact : {e.Message}"; }

		if ( error != null ) return ScanResult.From( report, 0, 0, error );

		int known = report.Entries.Count( x => x.Registered && document.Items.ContainsKey( x.Id ) );
		int added = document.AddNew( report );
		if ( added > 0 )
		{
			if ( previous != null ) FileSystem.Data.WriteAllText( RegistryPath + ".bak", previous );
			FileSystem.Data.WriteAllText( RegistryPath, Json.Serialize( document ) );
		}
		return ScanResult.From( report, known, added, null );
	}

	/// <summary>Scan automatique : une erreur est journalisée et ne bloque pas l'inventaire.</summary>
	public static void TryScan()
	{
		try { Print( Scan() ); }
		catch ( Exception e ) { Log.Error( $"[inventory] Scan impossible : {e.Message}" ); }
	}

	static void Print( ScanResult scan )
	{
		Log.Info( $"[inventory] {scan.Summary()}" );
		if ( scan.Error != null ) Log.Warning( $"[inventory] {scan.Error}" );
	}

	[ConCmd( "union_scan", ConVarFlags.Server )]
	public static void ScanCommand( Connection caller )
	{
		if ( caller != null && !caller.IsHost ) return;
		TryScan();
	}

	/// <summary>Écrit le rapport et ajoute au fichier de compléments les objets sans poids.</summary>
	public static ItemRegistryReport WriteReport()
	{
		var report = UnionItems.Inspect();
		FileSystem.Data.CreateDirectory( "union-inventory" );
		FileSystem.Data.WriteAllText( ReportPath, report.ToMarkdown() );
		// null : fichier illisible, ne pas écraser la saisie de l'exploitant.
		var overrides = UnionItems.ReadOverrides( message => Log.Warning( $"[inventory] {message}" ) );
		if ( overrides != null && overrides.AddMissing( report ) )
			FileSystem.Data.WriteAllText( UnionItems.OverridesPath, Json.Serialize( overrides ) );
		return report;
	}

	[ConCmd( "union_items_report", ConVarFlags.Server )]
	public static void Report( Connection caller )
	{
		if ( caller != null && !caller.IsHost ) return;
		var report = WriteReport();
		Log.Info( $"[inventory] {report.Total} objets détectés, {report.Registered} enregistrés, {report.Incompatible} incompatibles, " +
			$"{report.WithoutIcon} sans icône, {report.WithoutWeight} sans poids, {report.Duplicates.Count} doublons, {report.Errors.Count} erreurs." );
		foreach ( var entry in report.Entries )
			Log.Info( $"[inventory] {(entry.Registered ? "OK " : "NON")} {entry.Id} « {entry.Label} » {entry.Note}" );
		Log.Info( $"[inventory] Rapport écrit dans Data/{ReportPath}" );
	}

	[ConCmd( "union_give", ConVarFlags.Server )]
	public static void Give( Connection caller, string itemId, int quantity = 1 )
	{
		if ( caller == null || !caller.IsHost ) return;
		var inventory = Sandbox.Game.ActiveScene?.GetAllComponents<InventoryComponent>()
			.FirstOrDefault( x => x.Network.Owner == caller );
		var ok = inventory != null && inventory.Give( itemId, quantity );
		Log.Info( $"[inventory] union_give {itemId} x{quantity} : {(ok ? "ok" : "refusé")}" );
	}
}
