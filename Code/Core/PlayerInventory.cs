using System;
using System.Collections.Generic;

namespace UnionInventory;

public enum InventoryArea { Pocket, Backpack, Chest, Hands }

/// <summary>
/// Inventaire d'un personnage, sans dépendance au moteur : l'hôte l'instancie et valide chaque demande client.
/// Les coffres ne sont pas gérés ici (Get(Chest) renvoie null).
/// </summary>
public sealed class PlayerInventory
{
	public const int HandCount = 9;
	public const int PocketCount = 6;
	public const int BackpackCount = 6;

	Container _hands, _pocket;

	public BackpackInstance Bag { get; }
	public bool BackpackOwned => Bag.Owned;
	public bool BackpackEquipped => Bag.Equipped;
	public int SelectedHand { get; private set; }

	public PlayerInventory( int pocketMaxWeight = 20000, int backpackMaxWeight = 15000,
		IEnumerable<BackpackDefinition> backpacks = null )
	{
		_hands = new Container( HandCount, pocketMaxWeight );
		_pocket = new Container( PocketCount, pocketMaxWeight );
		Container.ShareLimit( _hands, _pocket, pocketMaxWeight );
		Bag = new BackpackInstance( backpacks ?? BackpackDefinition.Defaults( backpackMaxWeight ) );
	}

	public Container Get( InventoryArea area ) => area switch
	{
		InventoryArea.Hands => _hands,
		InventoryArea.Pocket => _pocket,
		InventoryArea.Backpack => BackpackEquipped ? Bag.Content : null,
		_ => null
	};

	/// <summary>Ajoute toute la quantité, ou rien. Réservé au serveur.</summary>
	public TransferResult Give( ItemType type, int quantity, InventoryArea area = InventoryArea.Pocket )
	{
		var container = Get( area );
		if ( container == null ) return TransferResult.Closed;
		var check = container.CheckAdd( type, quantity );
		if ( check == TransferResult.Ok ) container.Add( type, quantity );
		return check;
	}

	public TransferOutcome Move( InventoryArea fromArea, int fromSlot, InventoryArea toArea, int toSlot, int quantity,
		string itemId, int sourceRevision = -1, int targetRevision = -1 )
	{
		var from = Get( fromArea );
		var to = Get( toArea );
		if ( Stale( from, fromSlot, sourceRevision ) || Stale( to, toSlot, targetRevision ) )
			return new( TransferResult.Changed, quantity, 0 );
		return TransferService.MoveDetailed( from, fromSlot, to, toSlot, quantity, itemId );
	}

	static bool Stale( Container c, int slot, int revision ) =>
		revision >= 0 && c != null && slot >= 0 && slot < c.Slots.Length && c.Revision( slot ) != revision;

	public TransferResult Remove( InventoryArea area, int slot, int quantity, string itemId, int revision = -1 )
	{
		var container = Get( area );
		return Stale( container, slot, revision )
			? TransferResult.Changed
			: TransferService.Remove( container, slot, quantity, itemId );
	}

	/// <summary>Valide et consomme. L'appelant applique l'effet de <paramref name="used"/> seulement si le résultat est Ok.</summary>
	public TransferResult Use( InventoryArea area, int slot, string itemId, out ItemType used, int revision = -1 )
	{
		used = null;
		var container = Get( area );
		if ( container == null ) return TransferResult.Closed;
		if ( slot < 0 || slot >= container.Slots.Length ) return TransferResult.InvalidSlot;
		var stack = container.Slots[slot];
		if ( stack == null || stack.Type.Id != itemId || Stale( container, slot, revision ) ) return TransferResult.Changed;
		var type = stack.Type;
		if ( !type.Usable ) return TransferResult.NotUsable;
		if ( type.EquipsBackpack && (BackpackOwned || Bag.Find( type.BackpackTier ) == null) ) return TransferResult.Unavailable;
		if ( type.EquipsBackpack || type.ConsumeOnUse )
		{
			var result = TransferService.Remove( container, slot, 1, itemId );
			if ( result != TransferResult.Ok ) return result;
		}
		if ( type.EquipsBackpack ) Bag.Replace( Bag.Find( type.BackpackTier ) );
		used = type;
		return TransferResult.Ok;
	}

	public bool SetBackpackEquipped( bool equipped ) => Bag.SetEquipped( equipped );

	public bool SetBackpackOwned( bool owned ) => Bag.SetOwned( owned );

	public bool Select( int hand )
	{
		if ( hand < 0 || hand >= HandCount ) return false;
		SelectedHand = hand;
		return true;
	}

	public CharacterInventoryData Capture()
	{
		var data = new CharacterInventoryData
		{
			Version = InventorySaveCodec.CurrentVersion,
			Hands = InventorySaveCodec.Capture( _hands ),
			Pocket = InventorySaveCodec.Capture( _pocket ),
			SelectedHand = SelectedHand
		};
		Bag.Capture( data );
		return data;
	}

	/// <summary>Construit un inventaire complet ou rien : une sauvegarde invalide ne produit aucun objet.</summary>
	public static bool TryRestore( CharacterInventoryData data, Func<string, ItemType> find, out PlayerInventory restored,
		out string error, int pocketMaxWeight = 20000, int backpackMaxWeight = 15000,
		IEnumerable<BackpackDefinition> backpacks = null )
	{
		restored = null;
		if ( data == null || !InventorySaveCodec.IsSupported( data.Version ) || data.SelectedHand < 0 || data.SelectedHand >= HandCount )
		{
			error = "Version ou état du personnage incompatible.";
			return false;
		}
		var result = new PlayerInventory( pocketMaxWeight, backpackMaxWeight, backpacks );
		if ( !InventorySaveCodec.TryRestore( data.Hands, HandCount, int.MaxValue, find, out var hands, out error, true ) ||
			!InventorySaveCodec.TryRestore( data.Pocket, PocketCount, int.MaxValue, find, out var pocket, out error, true ) ||
			!result.Bag.TryRestore( data, find, out error ) )
			return false;
		Container.ShareLimit( hands, pocket, pocketMaxWeight );
		result._hands = hands;
		result._pocket = pocket;
		result.SelectedHand = data.SelectedHand;
		restored = result;
		return true;
	}
}
