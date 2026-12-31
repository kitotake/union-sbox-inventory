using System;

namespace UnionInventory;

public enum TransferResult { Ok, Closed, InvalidSlot, Changed, InvalidQuantity, StackFull, TooHeavy, NotUsable, Partial, Unavailable, NoDropPosition, InsufficientFunds }
public readonly record struct TransferOutcome( TransferResult Result, int Requested, int Moved )
{
	public bool Succeeded => Result is TransferResult.Ok or TransferResult.Partial;
}

/// <summary>
/// Valide tout avant de modifier : une opération réussit ou ne change rien.
/// itemId est l'objet que le client croyait manipuler (accès simultanés).
/// </summary>
public static class TransferService
{
	/// <summary>Choisit le premier stockage autorisé pouvant recevoir toute la pile.</summary>
	public static TransferResult FindDestination( ItemType type, int quantity, out Container destination, params Container[] candidates ) =>
		FindDestination( type, quantity, null, out destination, candidates );

	public static TransferResult FindDestination( ItemType type, int quantity, string data, out Container destination, params Container[] candidates )
	{
		destination = null;
		var failure = TransferResult.StackFull;
		foreach ( var candidate in candidates )
		{
			if ( candidate == null ) continue;
			var check = candidate.CheckAdd( type, quantity, data );
			if ( check == TransferResult.Ok ) { destination = candidate; return check; }
			if ( check == TransferResult.TooHeavy ) failure = check;
			else if ( check == TransferResult.InvalidQuantity ) return check;
		}
		return failure;
	}

	static TransferResult Check( Container c, int slot, int quantity, string itemId )
	{
		if ( c == null || c.IsClosed ) return TransferResult.Closed;
		if ( slot < 0 || slot >= c.Slots.Length ) return TransferResult.InvalidSlot;
		var s = c.Slots[slot];
		if ( s == null || s.Type.Id != itemId ) return TransferResult.Changed;
		if ( quantity <= 0 || quantity > s.Quantity ) return TransferResult.InvalidQuantity;
		return TransferResult.Ok;
	}

	/// <summary>Déplace, divise, fusionne (jusqu'à MaxStack) ou échange.</summary>
	public static TransferResult Move( Container from, int fromSlot, Container to, int toSlot, int quantity, string itemId ) =>
		MoveDetailed( from, fromSlot, to, toSlot, quantity, itemId ).Result;

	public static TransferOutcome MoveDetailed( Container from, int fromSlot, Container to, int toSlot, int quantity, string itemId )
	{
		TransferOutcome Fail( TransferResult result ) => new( result, quantity, 0 );
		var check = Check( from, fromSlot, quantity, itemId );
		if ( check != TransferResult.Ok ) return Fail( check );
		if ( to == null || to.IsClosed ) return Fail( TransferResult.Closed );
		if ( toSlot < 0 || toSlot >= to.Slots.Length ) return Fail( TransferResult.InvalidSlot );
		if ( from == to && fromSlot == toSlot ) return Fail( TransferResult.Unavailable );

		var source = from.Slots[fromSlot];
		var target = to.Slots[toSlot];
		if ( quantity < source.Quantity && !source.Type.CanSplit ) return Fail( TransferResult.InvalidQuantity );
		bool across = !from.SharesLimitWith( to );

		if ( target != null && !target.Matches( itemId, source.Data ) )
		{
			if ( quantity != source.Quantity ) return Fail( TransferResult.StackFull );
			if ( across )
			{
				long diff = (long)source.Type.Weight * source.Quantity - (long)target.Type.Weight * target.Quantity;
				// Seul le côté qui s'alourdit est contrôlé : en surcharge, on peut échanger contre plus léger.
				if ( (diff > 0 && to.Load + diff > to.MaxWeight) || (diff < 0 && from.Load - diff > from.MaxWeight) )
					return Fail( TransferResult.TooHeavy );
			}
			from.Slots[fromSlot] = target;
			to.Slots[toSlot] = source;
			from.Touch( fromSlot );
			to.Touch( toSlot );
			return new( TransferResult.Ok, quantity, quantity );
		}

		int moved = target == null ? quantity : Math.Min( quantity, target.Type.MaxStack - target.Quantity );
		if ( moved <= 0 ) return Fail( TransferResult.StackFull );
		if ( across && source.Type.Weight > 0 )
		{
			long room = Math.Max( 0L, to.MaxWeight - to.Load ) / source.Type.Weight;
			if ( room < moved )
			{
				if ( room == 0 || !source.Type.CanSplit ) return Fail( TransferResult.TooHeavy );
				moved = (int)room;
			}
		}
		if ( !source.Type.CanSplit && moved != source.Quantity ) return Fail( TransferResult.InvalidQuantity );

		if ( target == null ) to.Slots[toSlot] = new ItemStack { Type = source.Type, Quantity = moved, Data = source.Data };
		else target.Quantity += moved;

		source.Quantity -= moved;
		if ( source.Quantity == 0 ) from.Slots[fromSlot] = null;
		from.Touch( fromSlot );
		to.Touch( toSlot );
		return new( moved == quantity ? TransferResult.Ok : TransferResult.Partial, quantity, moved );
	}

	public static TransferResult Remove( Container c, int slot, int quantity, string itemId )
	{
		var check = Check( c, slot, quantity, itemId );
		if ( check != TransferResult.Ok ) return check;
		c.Slots[slot].Quantity -= quantity;
		if ( c.Slots[slot].Quantity == 0 ) c.Slots[slot] = null;
		c.Touch( slot );
		return TransferResult.Ok;
	}
}
