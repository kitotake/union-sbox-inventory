using System;
using Sandbox;

namespace UnionInventory;

public sealed partial class InventoryComponent
{
	Guid _characterId;
	public Guid PersistentCharacterId => _characterId;
	public InventorySaveResult LastPersistenceResult { get; private set; } = new( InventorySaveStatus.NotBound );

	static ItemType FindSavedType( string id ) => ItemDefinition.Find( id )?.ToType();

	CharacterInventoryData CaptureCharacter() => new()
	{
		Version = InventorySaveCodec.CurrentVersion,
		Hands = InventorySaveCodec.Capture( Hands ), Pocket = InventorySaveCodec.Capture( Bag ),
		Backpack = InventorySaveCodec.Capture( Backpack ), BackpackOwned = _backpackOwned,
		BackpackEquipped = _backpackEquipped, SelectedHand = SelectedHand
	};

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
		if ( data.Version != InventorySaveCodec.CurrentVersion || data.SelectedHand < 0 || data.SelectedHand >= HandCount ||
			(data.BackpackEquipped && !data.BackpackOwned) )
			return LastPersistenceResult = new( InventorySaveStatus.InvalidData, "Version ou état du personnage incompatible." );
		if ( !InventorySaveCodec.TryRestore( data.Hands, HandCount, int.MaxValue, FindSavedType, out var hands, out var error ) ||
			!InventorySaveCodec.TryRestore( data.Pocket, PocketCount, MaxWeight, FindSavedType, out var bag, out error ) ||
			!InventorySaveCodec.TryRestore( data.Backpack, BackpackCount, BackpackMaxWeight, FindSavedType, out var backpack, out error ) )
			return LastPersistenceResult = new( InventorySaveStatus.InvalidData, error );
		if ( !data.BackpackEquipped && Array.Exists( backpack.Slots, x => x != null ) )
			return LastPersistenceResult = new( InventorySaveStatus.InvalidData, "Sac non équipé avec contenu." );
		_hands = hands; _bag = bag; _backpack = backpack;
		_backpackOwned = data.BackpackOwned; _backpackEquipped = data.BackpackEquipped;
		BackpackVisible = _backpackEquipped; SelectedHand = data.SelectedHand; _characterId = characterId;
		HandSelected?.Invoke( this, SelectedHand );
		Push();
		return LastPersistenceResult = new( InventorySaveStatus.Ok );
	}

	public InventorySaveResult SaveCharacterInventory()
	{
		if ( !Networking.IsHost || _characterId == Guid.Empty ) return new( InventorySaveStatus.NotBound );
		return LastPersistenceResult = InventoryPersistence.Write( "characters", _characterId, CaptureCharacter() );
	}

	void SaveCharacterChange()
	{
		if ( _characterId != Guid.Empty ) SaveCharacterInventory();
	}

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
