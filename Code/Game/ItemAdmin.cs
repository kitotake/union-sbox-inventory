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
		var result = ScanResult.From( report, known, added, null );
		WriteAdminHistory( "host", "Scan catalogue", "*", result.Summary() );
		return result;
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
		if ( scan.WithoutWeight > 0 )
			Log.Info( $"[inventory] Poids à compléter dans Data/{UnionItems.OverridesPath} : DefaultWeight couvre les équipements, chaque entité demande son propre Weight." );
		if ( scan.Error != null ) Log.Warning( $"[inventory] {scan.Error}" );
	}

	public const string AdminHistoryPath = "union-inventory/admin-history.log";

	/// <summary>Modifie uniquement les champs réellement pris en charge par ItemOverrides.</summary>
	public static bool UpdateOverride( string itemId, string displayName, int weight, bool canDrop, bool canStore, string admin = "host" )
	{
		if ( !Networking.IsHost || string.IsNullOrWhiteSpace( itemId ) || weight < 0 ) return false;
		var report = UnionItems.Inspect();
		if ( !report.Entries.Any( x => string.Equals( x.Id, itemId, StringComparison.Ordinal ) ) ) return false;

		var overrides = UnionItems.ReadOverrides( message => Log.Warning( $"[inventory] {message}" ) );
		if ( overrides == null ) return false;
		overrides.Items ??= new();
		if ( !overrides.Items.TryGetValue( itemId, out var entry ) )
			entry = new ItemOverride();
		entry.DisplayName = string.IsNullOrWhiteSpace( displayName ) ? null : displayName.Trim();
		entry.Weight = weight;
		entry.CanDrop = canDrop;
		entry.CanStore = canStore;
		overrides.Items[itemId] = entry;

		try
		{
			FileSystem.Data.CreateDirectory( "union-inventory" );
			if ( FileSystem.Data.FileExists( UnionItems.OverridesPath ) )
			{
				var old = FileSystem.Data.ReadAllText( UnionItems.OverridesPath );
				FileSystem.Data.WriteAllText( UnionItems.OverridesPath + ".bak", old );
			}
			FileSystem.Data.WriteAllText( UnionItems.OverridesPath, Json.Serialize( overrides ) );
			UnionItems.Refresh();
			WriteAdminHistory( admin, "Modification objet", itemId, $"Weight={weight}; DisplayName={entry.DisplayName}; CanDrop={canDrop}; CanStore={canStore}" );
			return true;
		}
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Échec sauvegarde override {itemId}: {e.Message}" );
			return false;
		}
	}

	public static bool ResetOverride( string itemId, string admin = "host" )
	{
		if ( !Networking.IsHost || string.IsNullOrWhiteSpace( itemId ) ) return false;
		var overrides = UnionItems.ReadOverrides( message => Log.Warning( $"[inventory] {message}" ) );
		if ( overrides?.Items == null || !overrides.Items.Remove( itemId ) ) return false;
		try
		{
			if ( FileSystem.Data.FileExists( UnionItems.OverridesPath ) )
				FileSystem.Data.WriteAllText( UnionItems.OverridesPath + ".bak", FileSystem.Data.ReadAllText( UnionItems.OverridesPath ) );
			FileSystem.Data.WriteAllText( UnionItems.OverridesPath, Json.Serialize( overrides ) );
			UnionItems.Refresh();
			WriteAdminHistory( admin, "Réinitialisation objet", itemId, "Configuration personnalisée supprimée" );
			return true;
		}
		catch ( Exception e ) { Log.Error( $"[inventory] Échec réinitialisation {itemId}: {e.Message}" ); return false; }
	}

	static void WriteAdminHistory( string admin, string action, string itemId, string details )
	{
		try
		{
			FileSystem.Data.CreateDirectory( "union-inventory" );
			var line = $"{DateTime.UtcNow:O} | {admin} | {action} | {itemId} | {details}";
			FileSystem.Data.WriteAllText( AdminHistoryPath,
				(FileSystem.Data.FileExists( AdminHistoryPath ) ? FileSystem.Data.ReadAllText( AdminHistoryPath ) + "\n" : "") + line );
		}
		catch ( Exception e ) { Log.Warning( $"[inventory] Historique admin indisponible: {e.Message}" ); }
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
		WriteAdminHistory( caller.ToString(), ok ? "Don objet" : "Don refusé", itemId, $"Quantité={quantity}; cible=host" );
		Log.Info( $"[inventory] union_give {itemId} x{quantity} : {(ok ? "ok" : "refusé")}" );
	}
}
