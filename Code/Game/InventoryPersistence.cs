using System;
using Sandbox;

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

	static string PathFor( string kind, Guid id ) => $"union-inventory/{kind}/{id:N}.json";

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
		FileSystem.Data.WriteAllText( destination, Json.Serialize( copy ) );
		if ( ReadCopy( destination )?.Sequence != sequence ) throw new InvalidOperationException( "Écriture de sauvegarde incomplète." );
	}

	// Un transfert entre un personnage et un coffre doit être rejoué intégralement après interruption.
	static void Recover()
	{
		if ( !FileSystem.Data.FileExists( JournalPath ) ) return;
		var pending = Json.Deserialize<PendingBatch>( FileSystem.Data.ReadAllText( JournalPath ) );
		if ( pending?.Entries == null || pending.Entries.Length == 0 ) throw new InvalidOperationException( "Journal de sauvegarde invalide." );
		foreach ( var entry in pending.Entries ) Apply( entry );
		FileSystem.Data.DeleteFile( JournalPath );
	}

	public static InventorySaveResult Read<T>( string kind, Guid id, out T data ) where T : class
	{
		data = null;
		if ( id == Guid.Empty ) return new( InventorySaveStatus.NotBound, "Identifiant persistant manquant." );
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
		if ( id == Guid.Empty ) return new( InventorySaveStatus.NotBound, "Identifiant persistant manquant." );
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
		if ( characterId == Guid.Empty || chestId == Guid.Empty ) return new( InventorySaveStatus.NotBound );
		try
		{
			Recover();
			var batch = new PendingBatch { Entries = new[] {
				new PendingWrite { Kind = "characters", Id = characterId, JsonData = Json.Serialize( character ) },
				new PendingWrite { Kind = "chests", Id = chestId, JsonData = Json.Serialize( chest ) }
			} };
			FileSystem.Data.CreateDirectory( "union-inventory" );
			var journal = Json.Serialize( batch );
			FileSystem.Data.WriteAllText( JournalPath, journal );
			if ( FileSystem.Data.ReadAllText( JournalPath ) != journal ) throw new InvalidOperationException( "Journal incomplet." );
			Recover();
			return new( InventorySaveStatus.Ok );
		}
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Sauvegarde du transfert : {e.Message}" );
			return new( InventorySaveStatus.IoError, e.Message );
		}
	}
}
