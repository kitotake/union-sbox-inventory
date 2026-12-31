using System;
using Sandbox;

namespace UnionInventory;

/// <summary>Coffre. Son contenu n'existe que chez l'hôte.</summary>
public sealed class StorageComponent : Component, Component.IPressable
{
	[Property] public int SlotCount { get; set; } = 24;
	[Property] public int MaxWeight { get; set; } = 50000;
	[Property] public float MaxDistance { get; set; } = 150f;
	[Property] public ItemDefinition TestItem { get; set; }
	[Property] public int TestQuantity { get; set; } = 5;
	/// <summary>GUID stable et unique, configuré dans la scène pour chaque coffre persistant.</summary>
	[Property] public string PersistenceKey { get; set; }
	public Guid PersistentId { get; private set; }
	public bool PersistenceReady { get; private set; }
	public InventorySaveResult LastPersistenceResult { get; private set; } = new( InventorySaveStatus.NotBound );

	/// <summary>Règle de permission fournie côté hôte par le gamemode (propriétaire, groupe, métier...).</summary>
	public Func<Connection, bool> CanAccess { get; set; }
	/// <summary>Ouvre le coffre à tous quand aucune règle n'est fournie. Refusé par défaut.</summary>
	[Property] public bool PublicAccess { get; set; }

	public bool Allows( Connection connection )
	{
		if ( CanAccess == null ) return PublicAccess;
		try { return CanAccess( connection ); }
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Règle d'accès en erreur, coffre refusé : {e.Message}" );
			return false;
		}
	}

	Container _content;

	public Container Content
	{
		get
		{
			if ( _content != null ) return _content;
			_content = new Container( SlotCount, MaxWeight );
			if ( TestItem != null && TestItem.IsCatalogued ) _content.Add( TestItem.ToType(), TestQuantity );
			return _content;
		}
	}

	protected override void OnStart()
	{
		if ( !Networking.IsHost ) return;
		if ( SlotCount <= 0 || MaxWeight <= 0 || MaxDistance <= 0 )
		{
			LastPersistenceResult = new( InventorySaveStatus.InvalidData, "Configuration du coffre invalide." );
			Content.IsClosed = true;
			Log.Error( $"[inventory] Configuration invalide du coffre {GameObject.Name}." );
			return;
		}
		if ( !Guid.TryParse( PersistenceKey, out var id ) || id == Guid.Empty )
		{
			LastPersistenceResult = new( InventorySaveStatus.NotBound, "Identifiant de coffre manquant ou invalide." );
			Log.Warning( $"[inventory] Coffre {GameObject.Name} sans identifiant persistant valide." );
			return;
		}
		PersistentId = id;
		foreach ( var other in Scene.GetAllComponents<StorageComponent>() )
		{
			if ( other != this && other.IsValid() && Guid.TryParse( other.PersistenceKey, out var otherId ) && otherId == id )
			{
				LastPersistenceResult = new( InventorySaveStatus.InvalidData, "Identifiant de coffre en double." );
				Content.IsClosed = true;
				Log.Error( $"[inventory] Identifiant de coffre en double : {id}." );
				return;
			}
		}
		LastPersistenceResult = InventoryPersistence.Read<ChestInventoryData>( "chests", id, out var data );
		if ( LastPersistenceResult.Status == InventorySaveStatus.NotFound )
		{
			PersistenceReady = true;
			SaveContent();
			return;
		}
		if ( !LastPersistenceResult.Succeeded ) { Content.IsClosed = true; return; }
		if ( !InventorySaveCodec.IsSupported( data.Version ) ||
			!InventorySaveCodec.TryRestore( data.Slots, Content.Slots.Length, MaxWeight,
				UnionItems.Find, out var restored, out _, true ) )
		{
			LastPersistenceResult = new( InventorySaveStatus.InvalidData, "Sauvegarde du coffre incompatible." );
			Content.IsClosed = true;
			Log.Error( $"[inventory] Coffre {id} : sauvegarde incompatible, chargement annulé." );
			return;
		}
		_content = restored;
		PersistenceReady = true;
	}

	public ChestInventoryData Capture() => new() { Version = InventorySaveCodec.CurrentVersion, Slots = InventorySaveCodec.Capture( Content ) };
	internal void RecordSaveResult( InventorySaveResult result ) => LastPersistenceResult = result;
	public InventorySaveResult SaveContent()
	{
		if ( !Networking.IsHost || !PersistenceReady ) return new( InventorySaveStatus.NotBound );
		return LastPersistenceResult = InventoryPersistence.Write( "chests", PersistentId, Capture() );
	}

	bool IPressable.Press( IPressable.Event e )
	{
		var inventory = e.Source.Components.GetInAncestorsOrSelf<InventoryComponent>();
		if ( inventory == null ) return false;
		inventory.RequestOpen( this );
		return true;
	}

	protected override void OnDestroy()
	{
		if ( _content != null ) _content.IsClosed = true;
	}
}
