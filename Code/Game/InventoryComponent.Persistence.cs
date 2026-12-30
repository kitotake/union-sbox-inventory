using System;
using Sandbox;

namespace UnionInventory;

public sealed partial class InventoryComponent
{
	Guid _characterId;
	public Guid PersistentCharacterId => _characterId;
	public InventorySaveResult LastPersistenceResult { get; private set; } = new( InventorySaveStatus.NotBound );

	static ItemType FindSavedType( string id ) => UnionItems.Find( id );

	CharacterInventoryData CaptureCharacter()
	{
		var data = new CharacterInventoryData
		{
			Version = InventorySaveCodec.CurrentVersion,
			Hands = InventorySaveCodec.Capture( Hands ), Pocket = InventorySaveCodec.Capture( Bag ),
			SelectedHand = SelectedHand
		};
		Pack.Owner = _characterId;
		Pack.Capture( data );
		return data;
	}

	/// <summary>À appeler par le système de personnages, après création de ce composant sur l'hôte.</summary>
	public InventorySaveResult LoadCharacterInventory( Guid characterId, bool createIfMissing = false )
	{
		if ( !Networking.IsHost || characterId == Guid.Empty ) return new( InventorySaveStatus.NotBound );
		if ( _characterId != Guid.Empty && _characterId != characterId )
			return new( InventorySaveStatus.InvalidData, "Ce composant est déjà lié à un autre personnage." );
		var result = InventoryPersistence.Read<CharacterInventoryData>( "characters", characterId, out var data );
		if ( result.Status == InventorySaveStatus.NotFound && createIfMissing )
		{
			result = InventoryPersistence.Write( "characters", characterId, CaptureCharacter() );
			if ( result.Succeeded ) _characterId = characterId;
			return LastPersistenceResult = result;
		}
		if ( !result.Succeeded ) return LastPersistenceResult = result;
		if ( !InventorySaveCodec.IsSupported( data.Version ) || data.SelectedHand < 0 || data.SelectedHand >= HandCount ||
			(data.BackpackOwner != Guid.Empty && data.BackpackOwner != characterId) )
			return LastPersistenceResult = new( InventorySaveStatus.InvalidData, "Version ou état du personnage incompatible." );
		var pack = NewPack();
		if ( !InventorySaveCodec.TryRestore( data.Hands, HandCount, int.MaxValue, FindSavedType, out var hands, out var error ) ||
			!InventorySaveCodec.TryRestore( data.Pocket, PocketCount, MaxWeight, FindSavedType, out var bag, out error ) ||
			!pack.TryRestore( data, FindSavedType, out error ) )
			return LastPersistenceResult = new( InventorySaveStatus.InvalidData, error );
		_hands = hands; _bag = bag; _pack = pack;
		BackpackVisible = pack.Equipped; SelectedHand = data.SelectedHand; _characterId = characterId;
		HandSelected?.Invoke( this, SelectedHand );
		Push();
		return LastPersistenceResult = new( InventorySaveStatus.Ok );
	}

	public InventorySaveResult SaveCharacterInventory()
	{
		if ( !Networking.IsHost || _characterId == Guid.Empty ) return new( InventorySaveStatus.NotBound );
		return LastPersistenceResult = InventoryPersistence.Write( "characters", _characterId, CaptureCharacter() );
	}

	// true aussi sans personnage lié : il n'y a alors rien à écrire.
	bool SaveCharacterChange() => _characterId == Guid.Empty || SaveCharacterInventory().Succeeded;

	void SaveChestTransfer( StorageComponent chest )
	{
		if ( !chest.IsValid() ) { SaveCharacterChange(); return; }
		if ( _characterId != Guid.Empty && chest.PersistenceReady )
		{
			LastPersistenceResult = InventoryPersistence.WriteTransfer( _characterId, CaptureCharacter(), chest.PersistentId, chest.Capture() );
			chest.RecordSaveResult( LastPersistenceResult );
		}
		else
		{
			SaveCharacterChange();
			chest.SaveContent();
		}
	}
}
