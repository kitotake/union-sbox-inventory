using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace UnionInventory;

public sealed class BackpackTier
{
	[Property] public string Id { get; set; }
	[Property] public string Label { get; set; }
	[Property] public int Price { get; set; }
	[Property] public int Slots { get; set; } = 6;
	[Property] public int MaxWeight { get; set; } = 15000;
	[Property] public bool Protected { get; set; }
}

public sealed partial class InventoryComponent
{
	/// <summary>Laisser vide pour les trois modèles par défaut. Doit contenir 'basic' sinon.</summary>
	[Property] public List<BackpackTier> BackpackTiers { get; set; } = new();

	/// <summary>Fourni par le gamemode. Sans lui, aucun achat n'est accepté.</summary>
	public static IInventoryEconomy Economy { get; set; }

	BackpackInstance _pack;
	BackpackInstance Pack => _pack ??= NewPack();

	BackpackInstance NewPack() => new( BackpackTiers is { Count: > 0 }
		? BackpackTiers.Select( x => new BackpackDefinition( x.Id, x.Label, x.Price, x.Slots, x.MaxWeight, x.Protected ) )
		: BackpackDefinition.Defaults( BackpackMaxWeight ) );

	/// <summary>Hôte : achète ou change de sac. Le contenu est conservé, sinon rien n'est débité.</summary>
	public TransferResult PurchaseBackpack( string tierId )
	{
		if ( !Networking.IsHost ) return TransferResult.Unavailable;
		var next = Pack.Find( tierId );
		var check = Pack.CheckReplace( next );
		if ( check != TransferResult.Ok ) return check;
		var economy = Economy;
		if ( economy == null ) return TransferResult.Unavailable;
		long steamId = Network.Owner?.SteamId.Value ?? 0;
		if ( !economy.TryCharge( _characterId, steamId, next.Price ) ) return TransferResult.InsufficientFunds;
		var undo = Pack.Snapshot();
		Pack.Replace( next );
		if ( !SaveCharacterChange() )
		{
			undo();
			economy.Refund( _characterId, steamId, next.Price );
			return TransferResult.Unavailable;
		}
		BackpackVisible = true;
		Push();
		return TransferResult.Ok;
	}

	/// <summary>Hôte : à appeler par le gamemode (mort, vol). Renvoie les piles perdues, ou null si rien n'est perdu.</summary>
	public IReadOnlyList<ItemStack> LoseBackpack()
	{
		if ( !Networking.IsHost ) return null;
		var undo = Pack.Snapshot();
		var lost = Pack.Lose();
		if ( lost == null ) return null;
		if ( !SaveCharacterChange() ) { undo(); return null; }
		BackpackVisible = false;
		Push();
		return lost;
	}

	[Rpc.Host]
	public void RequestBuyBackpack( string tierId, int requestId = 0 )
	{
		if ( Allowed() ) ApplyBuyBackpack( tierId, requestId );
	}

	public int BuyBackpack( string tierId )
	{
		int requestId = ++_nextRequestId;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyBuyBackpack( tierId, requestId );
		else RequestBuyBackpack( tierId, requestId );
		return requestId;
	}

	void ApplyBuyBackpack( string tierId, int requestId )
	{
		var result = PurchaseBackpack( tierId );
		CompleteAction( requestId, InventoryAction.Backpack, new( result, 1, result == TransferResult.Ok ? 1 : 0 ) );
	}
}
