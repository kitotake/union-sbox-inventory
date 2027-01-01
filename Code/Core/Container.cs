using System;

namespace UnionInventory;

public sealed record ItemType( string Id, string Label, int MaxStack, int Weight, bool Usable = false,
	string Description = "", string IconPath = "", string Category = "Objet", bool CanSplit = true,
	bool EquipsBackpack = false, bool ConsumeOnUse = true, string BackpackTier = "basic",
	int? BuyPrice = null, int? SellPrice = null, bool CanDrop = true, bool CanStore = true );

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
	public int MaxWeight { get; private set; }
	Container _partner;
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

	/// <summary>Décale toutes les révisions : une vue d'un autre personnage ne peut plus correspondre.</summary>
	public void Rebase( int offset )
	{
		for ( int i = 0; i < _revisions.Length; i++ ) _revisions[i] += offset;
	}

	/// <summary>Fige le contenu. L'action renvoyée le restaure si la sauvegarde échoue.</summary>
	public Action Snapshot()
	{
		var saved = new ItemStack[Slots.Length];
		for ( int i = 0; i < saved.Length; i++ )
			if ( Slots[i] is { } s ) saved[i] = new ItemStack { Type = s.Type, Quantity = s.Quantity, Data = s.Data };
		// Les révisions augmentent aussi à la restauration : une vue périmée reste refusée.
		return () =>
		{
			for ( int i = 0; i < saved.Length; i++ ) { Slots[i] = saved[i]; Touch( i ); }
		};
	}

	/// <summary>
	/// Applique les définitions rechargées aux piles existantes, sans toucher aux quantités ni à l'état.
	/// Une pile devenue trop grande ou trop lourde est conservée : on peut la retirer, pas l'augmenter.
	/// </summary>
	public bool Retype( Func<string, ItemType> find )
	{
		bool changed = false;
		for ( int i = 0; i < Slots.Length; i++ )
		{
			if ( Slots[i] is not { } s || find( s.Type.Id ) is not { } type || type == s.Type ) continue;
			Slots[i] = new ItemStack { Type = type, Quantity = s.Quantity, Data = s.Data };
			Touch( i );
			changed = true;
		}
		return changed;
	}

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

	/// <summary>Poids soumis à la limite : celui du conteneur, plus celui de son partenaire s'il en a un.</summary>
	public long Load => Weight + (_partner?.Weight ?? 0);

	/// <summary>Déplacer un objet entre ces deux conteneurs ne change pas la charge.</summary>
	public bool SharesLimitWith( Container other ) => other == this || (other != null && other == _partner);

	/// <summary>Soumet deux conteneurs (mains et poches) à une seule limite. Un contenu déjà au-delà est conservé.</summary>
	public static void ShareLimit( Container a, Container b, int maxWeight )
	{
		a._partner = b;
		b._partner = a;
		a.MaxWeight = b.MaxWeight = Math.Max( 0, maxWeight );
	}

	public TransferResult CheckAdd( ItemType type, int quantity, string data = null )
	{
		if ( IsClosed ) return TransferResult.Closed;
		if ( type == null || quantity <= 0 || type.MaxStack <= 0 || type.Weight < 0 ) return TransferResult.InvalidQuantity;
		if ( Load + (long)type.Weight * quantity > MaxWeight ) return TransferResult.TooHeavy;

		long room = 0;
		foreach ( var s in Slots )
			// Une pile déjà au-delà du maximum n'offre aucune place, sans en retirer aux autres cases.
			room += s == null ? type.MaxStack : s.Matches( type.Id, data ) ? Math.Max( 0, type.MaxStack - s.Quantity ) : 0;
		return room < quantity ? TransferResult.StackFull : TransferResult.Ok;
	}

	/// <summary>Place une pile dans une case vide précise, ou rien.</summary>
	public bool AddAt( int slot, ItemType type, int quantity, string data = null )
	{
		if ( slot < 0 || slot >= Slots.Length || Slots[slot] != null || quantity > type?.MaxStack
			|| CheckAdd( type, quantity, data ) != TransferResult.Ok ) return false;
		Slots[slot] = new ItemStack { Type = type, Quantity = quantity, Data = data };
		Touch( slot );
		return true;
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
					if ( n <= 0 ) continue;
					s.Quantity += n;
					quantity -= n;
					Touch( i );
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
