using System;

namespace UnionInventory;

public sealed class SavedStack
{
	public string Id { get; set; }
	public int Quantity { get; set; }
	public string Label { get; set; }
	public string Category { get; set; }
	public int UnitWeight { get; set; }
	/// <summary>Maximum valable à l'écriture (0 : ancienne sauvegarde). Justifie une pile au-delà du maximum actuel.</summary>
	public int MaxStack { get; set; }
	public string Data { get; set; }
}

public sealed class CharacterInventoryData
{
	public int Version { get; set; }
	public SavedStack[] Hands { get; set; }
	public SavedStack[] Pocket { get; set; }
	public SavedStack[] Backpack { get; set; }
	public bool BackpackOwned { get; set; }
	public bool BackpackEquipped { get; set; }
	public int SelectedHand { get; set; }
	public string BackpackTier { get; set; }
	public Guid BackpackInstanceId { get; set; }
	public Guid BackpackOwner { get; set; }
	/// <summary>Dernier achat de sac livré : écrit avec l'inventaire, donc atomique avec la livraison.</summary>
	public Guid LastPurchase { get; set; }
}

public sealed class ChestInventoryData
{
	public int Version { get; set; }
	public SavedStack[] Slots { get; set; }
}

public static class InventorySaveCodec
{
	public const int CurrentVersion = 2;
	/// <summary>Les sauvegardes de version 1 restent lisibles.</summary>
	public static bool IsSupported( int version ) => version >= 1 && version <= CurrentVersion;

	public static SavedStack[] Capture( Container container )
	{
		var result = new SavedStack[container.Slots.Length];
		for ( int i = 0; i < result.Length; i++ )
		{
			var stack = container.Slots[i];
			if ( stack == null ) continue;
			result[i] = new SavedStack { Id = stack.Type.Id, Quantity = stack.Quantity,
				Label = stack.Type.Label, Category = stack.Type.Category, UnitWeight = stack.Type.Weight, Data = stack.Data,
				MaxStack = Math.Max( stack.Type.MaxStack, stack.Quantity ) };
		}
		return result;
	}

	/// <summary>Construit un nouveau conteneur. Une erreur laisse l'état courant intact.</summary>
	/// <param name="keepExcess">
	/// Pour relire une sauvegarde : une limite abaissée ou un poids modifié depuis l'écriture ne doit pas
	/// rendre le contenu inaccessible. Une quantité que la sauvegarde ne justifie pas reste refusée.
	/// </param>
	public static bool TryRestore( SavedStack[] saved, int count, int maxWeight, Func<string, ItemType> find,
		out Container restored, out string error, bool keepExcess = false )
	{
		restored = null;
		error = null;
		if ( saved == null || saved.Length != count || count < 1 || count > 200 )
		{ error = "Nombre de cases incompatible."; return false; }
		var candidate = new Container( count, maxWeight );
		long weight = 0;
		for ( int i = 0; i < count; i++ )
		{
			var entry = saved[i];
			if ( entry == null ) continue;
			var type = string.IsNullOrWhiteSpace( entry.Id ) ? null : find( entry.Id );
			// Extension absente : l'objet externe est gardé tel quel, inutilisable, sans perte.
			if ( type == null && entry.Id?.IndexOf( ':' ) > 0 && entry.Quantity > 0 )
				type = new ItemType( entry.Id, entry.Label ?? entry.Id, entry.Quantity, Math.Max( 0, entry.UnitWeight ),
					Description: "Objet indisponible (extension absente).", Category: entry.Category ?? "Objet", CanSplit: false );
			if ( type == null || type.MaxStack <= 0 || type.Weight < 0 || entry.Quantity <= 0 ||
				(entry.Quantity > type.MaxStack && !(keepExcess && entry.Quantity <= entry.MaxStack)) )
			{ error = $"Objet ou quantité invalide en case {i} ({entry.Id})."; return false; }
			weight += (long)type.Weight * entry.Quantity;
			if ( !keepExcess && weight > candidate.MaxWeight ) { error = "Poids maximal dépassé."; return false; }
			candidate.Slots[i] = new ItemStack { Type = type, Quantity = entry.Quantity, Data = entry.Data };
			candidate.Touch( i );
		}
		restored = candidate;
		return true;
	}
}
