using System;
using System.Linq;
using Sandbox;

namespace UnionInventory;

public sealed partial class InventoryComponent
{
	Guid _characterId;
	public Guid PersistentCharacterId => _characterId;
	public InventorySaveResult LastPersistenceResult { get; private set; } = new( InventorySaveStatus.NotBound );

	/// <summary>
	/// Bloque toute action tant qu'aucun personnage n'est chargé. À ne désactiver que sur une scène
	/// de test : rien n'est alors sauvegardé pour le joueur.
	/// </summary>
	[Property] public bool RequireCharacter { get; set; } = true;

	public bool IsReady => _characterId != Guid.Empty || !RequireCharacter;

	Guid _lastPurchase;
	// Plancher des révisions : il ne fait que croître d'un personnage à l'autre.
	int _revisionFloor;

	int NextRevisionFloor() =>
		1 + new[] { Hands, Bag, Pack.Content }.SelectMany( x => x.CaptureRevisions() ).Max();

	static ItemType FindSavedType( string id ) => UnionItems.Find( id );

	CharacterInventoryData CaptureCharacter()
	{
		var data = new CharacterInventoryData
		{
			Version = InventorySaveCodec.CurrentVersion,
			Hands = InventorySaveCodec.Capture( Hands ), Pocket = InventorySaveCodec.Capture( Bag ),
			SelectedHand = SelectedHand, LastPurchase = _lastPurchase
		};
		Pack.Owner = _characterId;
		Pack.Capture( data );
		return data;
	}

	/// <summary>Identifiant de sauvegarde dérivé du SteamID : le même joueur retrouve son inventaire.</summary>
	public static Guid CharacterIdFor( long steamId ) => steamId <= 0 ? Guid.Empty
		: new Guid( 0x554E494F, 0x4E49, 0x4E56, (byte)(steamId >> 56), (byte)(steamId >> 48), (byte)(steamId >> 40),
			(byte)(steamId >> 32), (byte)(steamId >> 24), (byte)(steamId >> 16), (byte)(steamId >> 8), (byte)steamId );

	float _nextLoadAttempt = -1000f;

	/// <summary>Hôte : charge (ou crée) la sauvegarde du joueur. Un échec est retenté au plus toutes les 5 s.</summary>
	public void EnsurePlayerCharacter( long steamId )
	{
		if ( !Networking.IsHost || !RequireCharacter || _characterId != Guid.Empty || RealTime.Now < _nextLoadAttempt ) return;
		var id = CharacterIdFor( steamId );
		if ( id == Guid.Empty ) return;
		_nextLoadAttempt = RealTime.Now + 5f;
		var result = LoadCharacterInventory( id, true );
		if ( !result.Succeeded ) Log.Error( $"[inventory] Inventaire de {steamId} non chargé ({result.Status}) : {result.Message}" );
	}

	/// <summary>À appeler par le système de personnages, après création de ce composant sur l'hôte.</summary>
	public InventorySaveResult LoadCharacterInventory( Guid characterId, bool createIfMissing = false )
	{
		if ( !Networking.IsHost || characterId == Guid.Empty ) return new( InventorySaveStatus.NotBound );
		if ( _characterId != Guid.Empty && _characterId != characterId )
			return new( InventorySaveStatus.InvalidData, "Ce composant est déjà lié à un autre personnage." );
		// Deux composants liés au même personnage dupliqueraient ses objets.
		if ( Scene.GetAllComponents<InventoryComponent>().Any( x => x != this && x._characterId == characterId ) )
			return new( InventorySaveStatus.InvalidData, "Ce personnage est déjà chargé par un autre joueur." );
		// Avant de lire : sinon OnStart, exécuté après, ajouterait le kit de départ à la sauvegarde chargée.
		ApplyStarterKit();
		var result = InventoryPersistence.Read<CharacterInventoryData>( "characters", characterId, out var data );
		if ( result.Status == InventorySaveStatus.NotFound && createIfMissing )
		{
			result = InventoryPersistence.Write( "characters", characterId, CaptureCharacter() );
			if ( result.Succeeded ) { _characterId = characterId; _session++; Push(); ResolvePendingPurchase(); }
			return LastPersistenceResult = result;
		}
		if ( !result.Succeeded ) return LastPersistenceResult = result;
		if ( !InventorySaveCodec.IsSupported( data.Version ) || data.SelectedHand < 0 || data.SelectedHand >= HandCount ||
			(data.BackpackOwner != Guid.Empty && data.BackpackOwner != characterId) )
			return LastPersistenceResult = new( InventorySaveStatus.InvalidData, "Version ou état du personnage incompatible." );
		var pack = NewPack();
		if ( !InventorySaveCodec.TryRestore( data.Hands, HandCount, int.MaxValue, FindSavedType, out var hands, out var error, true ) ||
			!InventorySaveCodec.TryRestore( data.Pocket, PocketCount, int.MaxValue, FindSavedType, out var bag, out error, true ) ||
			!pack.TryRestore( data, FindSavedType, out error ) )
			return LastPersistenceResult = new( InventorySaveStatus.InvalidData, error );
		Container.ShareLimit( hands, bag, MaxWeight );
		// Calculé avant remplacement : couvre aussi le rechargement du même personnage.
		_revisionFloor = NextRevisionFloor();
		_session++;
		_open = null;
		hands.Rebase( _revisionFloor ); bag.Rebase( _revisionFloor ); pack.Content.Rebase( _revisionFloor );
		_lastPurchase = data.LastPurchase;
		_hands = hands; _bag = bag; _pack = pack;
		BackpackVisible = pack.Equipped; SelectedHand = data.SelectedHand; _characterId = characterId;
		HandSelected?.Invoke( this, SelectedHand );
		Push();
		ResolvePendingPurchase();
		return LastPersistenceResult = new( InventorySaveStatus.Ok );
	}

	/// <summary>Hôte : sauvegarde puis décharge le personnage. En cas d'échec, il reste chargé et intact.</summary>
	public InventorySaveResult UnloadCharacterInventory()
	{
		var saved = SaveCharacterInventory();
		if ( !saved.Succeeded ) return saved;
		_revisionFloor = NextRevisionFloor();
		_session++;
		_characterId = Guid.Empty;
		_lastPurchase = Guid.Empty;
		_open = null;
		DrawnHand = -1;
		_hands = _bag = null;
		_pack = null;
		_starterApplied = false;
		EnsureCarried();
		_hands.Rebase( _revisionFloor ); _bag.Rebase( _revisionFloor ); Pack.Content.Rebase( _revisionFloor );
		SelectedHand = 0;
		BackpackVisible = false;
		HandSelected?.Invoke( this, SelectedHand );
		Push();
		return saved;
	}

	/// <summary>Hôte : change de personnage sans déconnexion. Entre les deux, l'inventaire est fermé.</summary>
	public InventorySaveResult SwitchCharacter( Guid characterId, bool createIfMissing = false )
	{
		if ( !Networking.IsHost || characterId == Guid.Empty ) return new( InventorySaveStatus.NotBound );
		if ( _characterId == characterId ) return new( InventorySaveStatus.Ok );
		// Vérifié avant de décharger : un refus ne doit pas laisser le joueur sans personnage.
		if ( Scene.GetAllComponents<InventoryComponent>().Any( x => x != this && x._characterId == characterId ) )
			return new( InventorySaveStatus.InvalidData, "Ce personnage est déjà chargé par un autre joueur." );
		if ( _characterId != Guid.Empty )
		{
			var saved = UnloadCharacterInventory();
			if ( !saved.Succeeded ) return saved;
		}
		return LoadCharacterInventory( characterId, createIfMissing );
	}

	public InventorySaveResult SaveCharacterInventory()
	{
		if ( !Networking.IsHost || _characterId == Guid.Empty ) return new( InventorySaveStatus.NotBound );
		return LastPersistenceResult = InventoryPersistence.Write( "characters", _characterId, CaptureCharacter() );
	}

	// true aussi sans personnage lié : il n'y a alors rien à écrire.
	bool SaveCharacterChange() => _characterId == Guid.Empty || SaveCharacterInventory().Succeeded;

	bool SaveChestTransfer( StorageComponent chest )
	{
		if ( !chest.IsValid() ) return false;
		// Sans personnage (scène de test seulement), il n'y a que le coffre à écrire.
		if ( _characterId == Guid.Empty ) return !chest.PersistenceReady || chest.SaveContent().Succeeded;
		// Un coffre non persistant perdrait au redémarrage les objets d'un personnage persistant.
		if ( !chest.PersistenceReady ) return false;
		LastPersistenceResult = InventoryPersistence.WriteTransfer( _characterId, CaptureCharacter(), chest.PersistentId, chest.Capture() );
		chest.RecordSaveResult( LastPersistenceResult );
		return LastPersistenceResult.Succeeded;
	}

	/// <summary>Valide une modification déjà faite en mémoire, ou l'annule si l'écriture échoue.</summary>
	bool Commit( Action undo, StorageComponent chest = null )
	{
		if ( chest == null ? SaveCharacterChange() : SaveChestTransfer( chest ) ) return true;
		undo();
		return false;
	}
}
