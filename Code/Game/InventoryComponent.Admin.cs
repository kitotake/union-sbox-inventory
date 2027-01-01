using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace UnionInventory;

public sealed record AdminItem( string Id, string Label, string Source, bool Registered, int Weight, bool CanDrop, bool CanStore );
public sealed record AdminView( bool Allowed, string Notice, int Total, int Registered, int Incompatible,
	int WithoutWeight, int Duplicates, int Errors, AdminItem[] Items );

/// <summary>Panel administrateur : les droits sont vérifiés par l'hôte à chaque demande.</summary>
public sealed partial class InventoryComponent
{
	public const string DefaultAdminPermission = "union-inventory.admin";
	/// <summary>Fichier Data facultatif contenant l'identifiant complet affiché par le portail DXRP.</summary>
	public const string AdminPermissionPath = "union-inventory/admin-permission.txt";
	const int MaxWeightInput = 1_000_000;
	const int MaxNameLength = 64;

	/// <summary>Fournie par le mode de jeu : le joueur a-t-il cette permission de rang ?</summary>
	public static Func<InventoryComponent, string, bool> RankPermission { get; set; }

	/// <summary>Propriétaire : dernière réponse du panel.</summary>
	public AdminView Admin { get; private set; }
	public int AdminVersion { get; private set; }

	static string AdminPermission
	{
		get
		{
			var custom = FileSystem.Data.FileExists( AdminPermissionPath ) ? FileSystem.Data.ReadAllText( AdminPermissionPath ).Trim() : "";
			return custom.Length > 0 ? custom : DefaultAdminPermission;
		}
	}

	/// <summary>Hôte : l'hôte lui-même, ou un joueur dont le rang accorde la permission.</summary>
	internal bool CanAdmin()
	{
		if ( !Networking.IsHost ) return false;
		if ( Network.Owner == null ) return !Networking.IsActive;
		if ( Network.Owner.IsHost ) return true;
		try { return RankPermission?.Invoke( this, AdminPermission ) == true; }
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Vérification de permission en erreur, accès refusé : {e.Message}" );
			return false;
		}
	}

	string AdminName => Network.Owner == null ? "host" : $"{(long)Network.Owner.SteamId}";

	[Rpc.Host] public void RequestAdminView() { if ( Allowed() ) ApplyAdminView(); }
	[Rpc.Host] public void RequestAdminScan() { if ( Allowed() ) ApplyAdminScan(); }
	[Rpc.Host]
	public void RequestAdminUpdate( string itemId, string displayName, int weight, bool canDrop, bool canStore )
	{
		if ( Allowed() ) ApplyAdminUpdate( itemId, displayName, weight, canDrop, canStore );
	}
	[Rpc.Host] public void RequestAdminReset( string itemId ) { if ( Allowed() ) ApplyAdminReset( itemId ); }

	bool Direct => !Networking.IsActive && Networking.IsHost;
	public void OpenAdmin() { if ( Direct ) ApplyAdminView(); else RequestAdminView(); }
	public void ScanAdmin() { if ( Direct ) ApplyAdminScan(); else RequestAdminScan(); }
	public void UpdateAdmin( string itemId, string displayName, int weight, bool canDrop, bool canStore )
	{
		if ( Direct ) ApplyAdminUpdate( itemId, displayName, weight, canDrop, canStore );
		else RequestAdminUpdate( itemId, displayName, weight, canDrop, canStore );
	}
	public void ResetAdmin( string itemId ) { if ( Direct ) ApplyAdminReset( itemId ); else RequestAdminReset( itemId ); }

	void ApplyAdminView( string notice = null ) => SendAdmin( BuildAdminView( notice ) );

	internal AdminView BuildAdminView( string notice = null )
	{
		if ( !CanAdmin() )
		{
			Log.Warning( $"[inventory] Accès administrateur refusé à {AdminName}" );
			return new( false, "Accès refusé : permission de rang requise.", 0, 0, 0, 0, 0, 0, Array.Empty<AdminItem>() );
		}
		var report = UnionItems.Inspect();
		var overrides = UnionItems.ReadOverrides( _ => { } );
		var items = report.Entries.Select( entry =>
		{
			var current = UnionItems.Find( entry.Id );
			var custom = overrides?.Items?.GetValueOrDefault( entry.Id );
			return new AdminItem( entry.Id, current?.Label ?? custom?.DisplayName ?? entry.Label, entry.Source, entry.Registered,
				custom?.Weight ?? Math.Max( 0, current?.Weight ?? 0 ),
				custom?.CanDrop != false && (current?.CanDrop ?? true), custom?.CanStore != false && (current?.CanStore ?? true) );
		} ).ToArray();
		return new( true, notice, report.Total, report.Registered, report.Incompatible, report.WithoutWeight,
			report.Duplicates.Count, report.Errors.Count, items );
	}

	void ApplyAdminScan()
	{
		ApplyAdminView( CanAdmin() ? ItemAdmin.Scan().Summary() : null );
	}

	void ApplyAdminUpdate( string itemId, string displayName, int weight, bool canDrop, bool canStore )
	{
		if ( !CanAdmin() ) { ApplyAdminView(); return; }
		bool ok = weight >= 0 && weight <= MaxWeightInput && (displayName?.Length ?? 0) <= MaxNameLength
			&& ItemAdmin.UpdateOverride( itemId, displayName, weight, canDrop, canStore, AdminName );
		// Les piles déjà en mémoire prennent aussitôt le nouveau poids et les nouvelles règles.
		if ( ok ) ReloadCatalog( Scene );
		ApplyAdminView( ok ? "Configuration enregistrée." : "Enregistrement refusé (valeurs ou fichier invalides)." );
	}

	void ApplyAdminReset( string itemId )
	{
		if ( !CanAdmin() ) { ApplyAdminView(); return; }
		bool ok = ItemAdmin.ResetOverride( itemId, AdminName );
		if ( ok ) ReloadCatalog( Scene );
		ApplyAdminView( ok ? "Configuration réinitialisée." : "Aucune configuration à réinitialiser." );
	}

	void SendAdmin( AdminView view )
	{
		if ( Network.Owner == null ) { Admin = view; AdminVersion++; }
		else ReceiveAdmin( Json.Serialize( view ) );
	}

	[Rpc.Owner]
	void ReceiveAdmin( string json )
	{
		if ( Rpc.Caller != null && !Rpc.Caller.IsHost ) return;
		Admin = Json.Deserialize<AdminView>( json );
		AdminVersion++;
	}
}
