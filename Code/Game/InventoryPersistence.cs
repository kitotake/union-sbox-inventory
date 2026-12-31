using System;
using Sandbox;

using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace UnionInventory;

public enum InventorySaveStatus { Ok, NotFound, NotBound, InvalidData, IoError }
public readonly record struct InventorySaveResult( InventorySaveStatus Status, string Message = "" )
{
	public bool Succeeded => Status == InventorySaveStatus.Ok;
}

/// <summary>Stockage persistant dans le dossier Data de s&amp;box, sur l'hôte.</summary>
public static class InventoryPersistence
{
	const string JournalPath = "union-inventory/pending.json";
	public sealed class PendingWrite
	{
		public string Kind { get; set; }
		public Guid Id { get; set; }
		public string JsonData { get; set; }
	}
	public sealed class PendingBatch
	{
		public PendingWrite[] Entries { get; set; }
	}
	public sealed class SaveCopy
	{
		public long Sequence { get; set; }
		public string Data { get; set; }
		public ulong Checksum { get; set; }
	}

	static bool IsValidKind( string kind ) => kind == "characters" || kind == "chests" || kind == "purchases";

	static bool IsValidEntry( PendingWrite entry ) => entry != null
		&& IsValidKind( entry.Kind ) && entry.Id != Guid.Empty
		&& !string.IsNullOrWhiteSpace( entry.JsonData );

	static string PathFor( string kind, Guid id )
	{
		if ( !IsValidKind( kind ) || id == Guid.Empty )
			throw new ArgumentException( "Destination de sauvegarde invalide." );
		return $"union-inventory/{kind}/{id:N}.json";
	}

	// Somme de contrôle destinée à détecter une écriture interrompue ou un fichier endommagé.
	static ulong Checksum( string value )
	{
		ulong hash = 14695981039346656037UL;
		foreach ( char c in value ) hash = unchecked( (hash ^ c) * 1099511628211UL );
		return hash;
	}

	static SaveCopy ReadCopy( string path )
	{
		if ( !FileSystem.Data.FileExists( path ) ) return null;
		try
		{
			var copy = Json.Deserialize<SaveCopy>( FileSystem.Data.ReadAllText( path ) );
			return copy?.Data != null && copy.Sequence > 0 && Checksum( copy.Data ) == copy.Checksum ? copy : null;
		}
		catch ( Exception ) { return null; }
	}

	static SaveCopy Latest( string path )
	{
		var a = ReadCopy( path + ".0" );
		var b = ReadCopy( path + ".1" );
		if ( a == null && b == null && (FileSystem.Data.FileExists( path + ".0" ) || FileSystem.Data.FileExists( path + ".1" )) )
			throw new InvalidOperationException( "Les deux copies de sauvegarde sont illisibles." );
		return a == null ? b : b == null || a.Sequence >= b.Sequence ? a : b;
	}

	static void Apply( PendingWrite entry )
	{
		FileSystem.Data.CreateDirectory( $"union-inventory/{entry.Kind}" );
		var path = PathFor( entry.Kind, entry.Id );
		var previous = Latest( path );
		long sequence = (previous?.Sequence ?? 0) + 1;
		var copy = new SaveCopy { Sequence = sequence, Data = entry.JsonData, Checksum = Checksum( entry.JsonData ) };
		var destination = path + (sequence % 2 == 0 ? ".0" : ".1");
		try
		{
			FileSystem.Data.WriteAllText( destination, Json.Serialize( copy ) );
			if ( ReadCopy( destination )?.Sequence != sequence ) throw new InvalidOperationException( "Écriture de sauvegarde incomplète." );
		}
		catch ( Exception )
		{
			// L'appelant va annuler : la copie douteuse ne doit pas pouvoir être relue.
			TryDelete( destination );
			throw;
		}
	}

	// Un transfert entre un personnage et un coffre doit être rejoué intégralement après interruption.
	static void Recover()
	{
		if ( !FileSystem.Data.FileExists( JournalPath ) ) return;
		var text = FileSystem.Data.ReadAllText( JournalPath );
		PendingBatch pending = null;
		try { pending = Json.Deserialize<PendingBatch>( text ); }
		catch ( Exception ) { }
		// Valider l'intégralité du journal avant toute écriture : aucune entrée ne doit pouvoir
		// fabriquer un chemin hors des deux espaces autorisés, ni provoquer un rejeu partiel.
		bool valid = pending?.Entries is { Length: > 0 and <= 2 }
			&& pending.Entries.All( IsValidEntry )
			&& pending.Entries.Select( x => $"{x.Kind}:{x.Id:N}" ).Distinct().Count() == pending.Entries.Length;
		if ( !valid )
		{
			// Horodaté : une nouvelle quarantaine n'écrase pas la précédente.
			FileSystem.Data.WriteAllText( $"{JournalPath}.{DateTime.UtcNow.Ticks}.corrupt", text );
			FileSystem.Data.DeleteFile( JournalPath );
			Log.Error( $"[inventory] Journal invalide mis en quarantaine : {JournalPath}.*.corrupt" );
			return;
		}
		foreach ( var entry in pending.Entries ) Apply( entry );
		FileSystem.Data.DeleteFile( JournalPath );
	}

	static void TryDelete( string path )
	{
		try { if ( FileSystem.Data.FileExists( path ) ) FileSystem.Data.DeleteFile( path ); }
		catch ( Exception e ) { Log.Error( $"[inventory] Suppression de {path} : {e.Message}" ); }
	}

	public static InventorySaveResult Read<T>( string kind, Guid id, out T data ) where T : class
	{
		data = null;
		if ( !IsValidKind( kind ) || id == Guid.Empty ) return new( InventorySaveStatus.NotBound, "Identifiant ou espace persistant invalide." );
		try
		{
			Recover();
			var copy = Latest( PathFor( kind, id ) );
			if ( copy == null ) return new( InventorySaveStatus.NotFound, "Sauvegarde introuvable." );
			data = Json.Deserialize<T>( copy.Data );
			return data == null ? new( InventorySaveStatus.InvalidData, "Sauvegarde vide." ) : new( InventorySaveStatus.Ok );
		}
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Lecture {kind}/{id} : {e.Message}" );
			return new( InventorySaveStatus.IoError, e.Message );
		}
	}

	public static InventorySaveResult Write<T>( string kind, Guid id, T data )
	{
		if ( !IsValidKind( kind ) || id == Guid.Empty || data == null )
			return new( InventorySaveStatus.NotBound, "Identifiant, espace ou contenu persistant invalide." );
		try
		{
			Recover();
			Apply( new PendingWrite { Kind = kind, Id = id, JsonData = Json.Serialize( data ) } );
			return new( InventorySaveStatus.Ok );
		}
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Écriture {kind}/{id} : {e.Message}" );
			return new( InventorySaveStatus.IoError, e.Message );
		}
	}

	public static InventorySaveResult WriteTransfer( Guid characterId, CharacterInventoryData character, Guid chestId, ChestInventoryData chest )
	{
		if ( characterId == Guid.Empty || chestId == Guid.Empty || character == null || chest == null )
			return new( InventorySaveStatus.NotBound, "Identifiants ou données du transfert invalides." );
		try
		{
			Recover();
		}
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Sauvegarde du transfert : {e.Message}" );
			return new( InventorySaveStatus.IoError, e.Message );
		}
		try
		{
			var batch = new PendingBatch { Entries = new[] {
				new PendingWrite { Kind = "characters", Id = characterId, JsonData = Json.Serialize( character ) },
				new PendingWrite { Kind = "chests", Id = chestId, JsonData = Json.Serialize( chest ) }
			} };
			FileSystem.Data.CreateDirectory( "union-inventory" );
			var journal = Json.Serialize( batch );
			FileSystem.Data.WriteAllText( JournalPath, journal );
			if ( FileSystem.Data.ReadAllText( JournalPath ) != journal ) throw new InvalidOperationException( "Journal incomplet." );
		}
		catch ( Exception e )
		{
			TryDelete( JournalPath );
			Log.Error( $"[inventory] Sauvegarde du transfert : {e.Message}" );
			return new( InventorySaveStatus.IoError, e.Message );
		}
		// Point de validation : le journal est durable et SERA rejoué. Signaler un échec ici ferait
		// annuler en mémoire une opération qui réapparaîtrait au rejeu (duplication).
		try { Recover(); }
		catch ( Exception e ) { Log.Error( $"[inventory] Transfert journalisé, application différée : {e.Message}" ); }
		return new( InventorySaveStatus.Ok );
	}
}
