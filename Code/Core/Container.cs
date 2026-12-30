using System;

namespace UnionInventory;

public sealed record ItemType( string Id, string Label, int MaxStack, int Weight, bool Usable = false,
	string Description = "", string IconPath = "", string Category = "Objet", bool CanSplit = true,
	bool EquipsBackpack = false, bool ConsumeOnUse = true, string BackpackTier = "basic" );

public sealed class ItemStack
{
	public ItemType Type { get; init; }
	public int Quantity { get; set; }
	/// <summary>État propre à l'objet (opaque). Des états différents ne s'empilent jamais.</summary>
	public string Data { get; init; }

	public bool Matches( string id, string data ) => Type.Id == id && Data == data;
}

/// <summary>Conteneur générique : sac, coffre, casier. Modifié uniquement par l'hôte.</summary>
public sealed class Container
{
	public ItemStack[] Slots { get; }
	readonly int[] _revisions;
	public int MaxWeight { get; }
	public bool IsClosed { get; set; }

	public Container( int slotCount, int maxWeight, int firstRevision = 0 )
	{
		Slots = new ItemStack[Math.Clamp( slotCount, 1, 200 )];
		_revisions = new int[Slots.Length];
		Array.Fill( _revisions, firstRevision );
		MaxWeight = Math.Max( 0, maxWeight );
	}

	public int Revision( int slot ) => _revisions[slot];
	public int[] CaptureRevisions()
	{
		var result = new int[_revisions.Length];
		for ( int i = 0; i < result.Length; i++ ) result[i] = _revisions[i];
		return result;
	}
	internal void Touch( int slot ) => _revisions[slot]++;

	public long Weight
	{
		get
		{
			long total = 0;
			foreach ( var s in Slots )
				if ( s != null ) total += (long)s.Type.Weight * s.Quantity;
			return total;
		}
	}

	public TransferResult CheckAdd( ItemType type, int quantity, string data = null )
	{
		if ( IsClosed ) return TransferResult.Closed;
		if ( type == null || quantity <= 0 || type.MaxStack <= 0 || type.Weight < 0 ) return TransferResult.InvalidQuantity;
		if ( Weight + (long)type.Weight * quantity > MaxWeight ) return TransferResult.TooHeavy;

		long room = 0;
		foreach ( var s in Slots )
			room += s == null ? type.MaxStack : s.Matches( type.Id, data ) ? type.MaxStack - s.Quantity : 0;
		return room < quantity ? TransferResult.StackFull : TransferResult.Ok;
	}

	/// <summary>Ajoute toute la quantité, ou rien.</summary>
	public bool Add( ItemType type, int quantity, string data = null )
	{
		if ( CheckAdd( type, quantity, data ) != TransferResult.Ok ) return false;

		for ( int pass = 0; pass < 2; pass++ )
			for ( int i = 0; i < Slots.Length && quantity > 0; i++ )
			{
				var s = Slots[i];
				if ( pass == 0 && s != null && s.Matches( type.Id, data ) )
				{
					int n = Math.Min( quantity, type.MaxStack - s.Quantity );
					s.Quantity += n;
					quantity -= n;
					if ( n > 0 ) Touch( i );
				}
				else if ( pass == 1 && s == null )
				{
					int n = Math.Min( quantity, type.MaxStack );
					Slots[i] = new ItemStack { Type = type, Quantity = n, Data = data };
					quantity -= n;
					Touch( i );
				}
			}
		return true;
	}
}
