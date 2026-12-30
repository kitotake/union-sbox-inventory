using System;

namespace UnionInventory;

public sealed class SavedStack
{
	public string Id { get; set; }
	public int Quantity { get; set; }
	public string Label { get; set; }
	public string Category { get; set; }
	public int UnitWeight { get; set; }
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
}

public sealed class ChestInventoryData
{
	public int Version { get; set; }
	public SavedStack[] Slots { get; set; }
}

public static class InventorySaveCodec
{
	public const int CurrentVersion = 1;

	public static SavedStack[] Capture( Container container )
	{
		var result = new SavedStack[container.Slots.Length];
		for ( int i = 0; i < result.Length; i++ )
		{
			var stack = container.Slots[i];
			if ( stack == null ) continue;
			result[i] = new SavedStack { Id = stack.Type.Id, Quantity = stack.Quantity,
				Label = stack.Type.Label, Category = stack.Type.Category, UnitWeight = stack.Type.Weight };
		}
		return result;
	}

	/// <summary>Construit un nouveau conteneur. Une erreur laisse l'état courant intact.</summary>
	public static bool TryRestore( SavedStack[] saved, int count, int maxWeight, Func<string, ItemType> find,
		out Container restored, out string error )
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
			if ( type == null || type.MaxStack <= 0 || type.Weight < 0 || entry.Quantity <= 0 || entry.Quantity > type.MaxStack )
			{ error = $"Objet ou quantité invalide en case {i} ({entry.Id})."; return false; }
			weight += (long)type.Weight * entry.Quantity;
			if ( weight > candidate.MaxWeight ) { error = "Poids maximal dépassé."; return false; }
			candidate.Slots[i] = new ItemStack { Type = type, Quantity = entry.Quantity };
			candidate.Touch( i );
		}
		restored = candidate;
		return true;
	}
}
