using System;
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

/// <summary>
/// Facultatif, à implémenter par l'économie : true si l'opération a été débitée et non remboursée.
/// Permet de livrer après un redémarrage ; sans lui, l'achat interrompu est remboursé.
/// </summary>
public interface IInventoryEconomyStatus : IInventoryEconomy
{
	bool WasCharged( Guid operation );
}

/// <summary>Achat en cours, écrit avant le débit. Operation vide : rien en attente.</summary>
public sealed class PendingPurchase
{
	public Guid Operation { get; set; }
	public string TierId { get; set; }
	public int Price { get; set; }
	public long Connection { get; set; }
}

public sealed partial class InventoryComponent
{
	/// <summary>Laisser vide pour les trois modèles par défaut. Doit contenir 'basic' sinon.</summary>
	[Property] public List<BackpackTier> BackpackTiers { get; set; } = new();

	/// <summary>Fourni par le gamemode. Sans lui, aucun achat n'est accepté.</summary>
	public static IInventoryEconomy Economy { get; set; }

	BackpackInstance _pack;
	BackpackInstance Pack => _pack ??= NewPack();

	bool _invalidTiers;

	BackpackInstance NewPack()
	{
		if ( BackpackTiers is not { Count: > 0 } ) return new( BackpackDefinition.Defaults( BackpackMaxWeight ) );
		var custom = BackpackTiers.Select( x => x == null ? null
			: new BackpackDefinition( x.Id, x.Label, x.Price, x.Slots, x.MaxWeight, x.Protected ) ).ToArray();
		var error = BackpackDefinition.Validate( custom );
		_invalidTiers = error != null;
		if ( !_invalidTiers ) return new( custom );
		Log.Error( $"[inventory] Configuration des sacs refusée, achats désactivés : {error}" );
		return new( BackpackDefinition.Defaults( BackpackMaxWeight ) );
	}

	/// <summary>
	/// Contrôle boutique fourni par le gamemode (vendeur à proximité, droits...). Sans lui, les demandes
	/// d'achat venant des clients sont refusées.
	/// </summary>
	public static Func<InventoryComponent, string, bool> CanPurchaseBackpack { get; set; }

	/// <summary>Hôte : achète ou change de sac. Le contenu est conservé, sinon rien n'est débité.</summary>
	public TransferResult PurchaseBackpack( string tierId )
	{
		// Un achat exige toujours un personnage persistant, même sur une scène de test.
		if ( !Networking.IsHost || _characterId == Guid.Empty ) return TransferResult.Unavailable;
		// Un achat antérieur non soldé est réglé d'abord : jamais deux débits en parallèle.
		if ( !ResolvePendingPurchase() || _invalidTiers ) return TransferResult.Unavailable;
		var next = Pack.Find( tierId );
		var check = Pack.CheckReplace( next );
		if ( check != TransferResult.Ok ) return check;
		var economy = Economy;
		if ( economy == null ) return TransferResult.Unavailable;
		var pending = new PendingPurchase
		{
			Operation = Guid.NewGuid(), TierId = next.Id, Price = next.Price,
			Connection = Network.Owner?.SteamId.Value ?? 0
		};
		// Sans trace durable, aucun débit.
		if ( !InventoryPersistence.Write( "purchases", _characterId, pending ).Succeeded ) return TransferResult.Unavailable;
		try
		{
			if ( !economy.TryCharge( pending.Operation, _characterId, pending.Connection, pending.Price ) )
			{
				ClearPendingPurchase();
				return TransferResult.InsufficientFunds;
			}
		}
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Débit en erreur, opération {pending.Operation} : {e.Message}" );
			RefundPurchase( economy, pending );
			return TransferResult.Unavailable;
		}
		var result = DeliverPurchase( pending, next );
		if ( result != TransferResult.Ok ) { RefundPurchase( economy, pending ); return result; }
		ClearPendingPurchase();
		return TransferResult.Ok;
	}

	// La livraison et la référence de l'achat partent dans la même écriture.
	TransferResult DeliverPurchase( PendingPurchase pending, BackpackDefinition next )
	{
		var undo = Pack.Snapshot();
		var previous = _lastPurchase;
		var result = Pack.Replace( next );
		if ( result != TransferResult.Ok ) return result;
		_lastPurchase = pending.Operation;
		if ( !Commit( () => { undo(); _lastPurchase = previous; } ) ) return TransferResult.Unavailable;
		BackpackVisible = true;
		Push();
		return TransferResult.Ok;
	}

	// Refund est sans effet si rien n'a été débité. En échec, la trace reste et sera reprise.
	bool RefundPurchase( IInventoryEconomy economy, PendingPurchase pending )
	{
		try { economy.Refund( pending.Operation, _characterId, pending.Connection, pending.Price ); }
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Remboursement différé, opération {pending.Operation} : {e.Message}" );
			return false;
		}
		return ClearPendingPurchase();
	}

	bool ClearPendingPurchase() =>
		InventoryPersistence.Write( "purchases", _characterId, new PendingPurchase() ).Succeeded;

	/// <summary>Hôte : règle un achat interrompu. false : encore en attente, les achats restent bloqués.</summary>
	public bool ResolvePendingPurchase()
	{
		if ( !Networking.IsHost || _characterId == Guid.Empty ) return false;
		var read = InventoryPersistence.Read<PendingPurchase>( "purchases", _characterId, out var pending );
		if ( read.Status == InventorySaveStatus.NotFound ) return true;
		if ( !read.Succeeded ) return false;
		if ( pending.Operation == Guid.Empty ) return true;
		if ( pending.Operation == _lastPurchase ) return ClearPendingPurchase();
		var economy = Economy;
		if ( economy == null ) return false;
		try
		{
			if ( economy is IInventoryEconomyStatus status && status.WasCharged( pending.Operation ) )
			{
				var next = Pack.Find( pending.TierId );
				if ( Pack.CheckReplace( next ) == TransferResult.Ok )
					return DeliverPurchase( pending, next ) == TransferResult.Ok && ClearPendingPurchase();
			}
		}
		catch ( Exception e )
		{
			Log.Error( $"[inventory] Reprise d'achat {pending.Operation} : {e.Message}" );
			return false;
		}
		return RefundPurchase( economy, pending );
	}

	/// <summary>
	/// Hôte : rend un sac perdu (vol annulé, réanimation). L'appelant garantit qu'une même perte
	/// n'est restituée qu'une fois et que les piles n'existent plus ailleurs.
	/// </summary>
	public TransferResult RestoreBackpack( string tierId, IReadOnlyList<ItemStack> content )
	{
		if ( !Networking.IsHost || !IsReady ) return TransferResult.Unavailable;
		var undo = Pack.Snapshot();
		var result = Pack.Restore( Pack.Find( tierId ), content );
		if ( result != TransferResult.Ok ) return result;
		if ( !Commit( undo ) ) return TransferResult.Unavailable;
		BackpackVisible = true;
		Push();
		return TransferResult.Ok;
	}

	/// <summary>Hôte : à appeler par le gamemode (mort, vol). Renvoie les piles perdues, ou null si rien n'est perdu.</summary>
	public IReadOnlyList<ItemStack> LoseBackpack()
	{
		if ( !Networking.IsHost || !IsReady ) return null;
		var undo = Pack.Snapshot();
		var lost = Pack.Lose();
		if ( lost == null || !Commit( undo ) ) return null;
		BackpackVisible = false;
		Push();
		return lost;
	}

	[Rpc.Host]
	public void RequestBuyBackpack( string tierId, int requestId = 0, int session = -1 )
	{
		if ( Allowed() && CurrentSession( session, requestId ) ) ApplyBuyBackpack( tierId, requestId );
	}

	public int BuyBackpack( string tierId )
	{
		int requestId = ++_nextRequestId;
		if ( !Networking.IsActive && Networking.IsHost ) ApplyBuyBackpack( tierId, requestId );
		else RequestBuyBackpack( tierId, requestId, View?.Session ?? -1 );
		return requestId;
	}

	void ApplyBuyBackpack( string tierId, int requestId )
	{
		if ( RefuseIfBlocked( requestId, InventoryAction.Backpack ) ) return;
		bool allowed = false;
		try { allowed = CanPurchaseBackpack?.Invoke( this, tierId ) == true; }
		catch ( Exception e ) { Log.Error( $"[inventory] Règle boutique en erreur, achat refusé : {e.Message}" ); }
		var result = allowed ? PurchaseBackpack( tierId ) : TransferResult.Unavailable;
		CompleteAction( requestId, InventoryAction.Backpack, new( result, 1, result == TransferResult.Ok ? 1 : 0 ) );
	}
}
