using System;
using System.Linq;
using Dxura.RP.Game;
using Dxura.RP.Shared;
using Sandbox;

namespace UnionInventory;

/// <summary>Commande de discussion /giveitem, découverte par DXRP via ICommand.</summary>
public sealed class GiveItemCommand : ICommand
{
	public const Permission Required = Permission.CommandGiveEquipment;
	const string Prefix = "[Union Inventory] ";

	public string Command => "giveitem";
	public string Help => "Donne un objet de Union Inventory à un joueur connecté.";
	public CommandForm[] Usage => new[] { new CommandForm( "<joueur> <objet> <quantité>" ) };
	public Permission[] RequiredPermissions => new[] { Required };

	public bool ExecuteHost( Player caller, string[] args, string raw )
	{
		if ( !Networking.IsHost || !caller.IsValid() ) return true;
		// DXRP filtre déjà sur RequiredPermissions ; contrôle répété avant toute modification.
		if ( !RankSystem.HasPermission( caller.SteamId, Required ) )
		{
			caller.ChatError( Prefix + "Permission refusée." );
			return true;
		}

		var players = GameUtils.Players.Where( x => x.IsValid() ).ToList();
		// Force la construction du catalogue avant de le lister.
		var report = UnionItems.Inspect();
		var items = report.Entries.Where( x => x.Registered ).Select( x => new GiveItem( x.Id, x.Label ) ).ToList();
		var request = GiveItemRequest.Parse( args, caller.SteamId,
			players.Select( x => new GivePlayer( x.SteamId, x.DisplayName, x.SteamName ) ).ToList(),
			// Les objets sans poids restent reconnus, pour expliquer le refus.
			items.Concat( report.Entries.Where( x => !x.Registered && x.MissingWeight ).Select( x => new GiveItem( x.Id, x.Label ) )
				.Where( x => !items.Any( y => string.Equals( y.Label, x.Label, StringComparison.OrdinalIgnoreCase ) ) ) ).ToList() );
		if ( request == null ) return false;
		if ( request.Error != null )
		{
			caller.ChatError( Prefix + request.Error );
			return true;
		}
		if ( UnionItems.Find( request.Item.Id ) == null )
		{
			caller.ChatError( Prefix + $"Poids non configuré : {request.Item.Id}" );
			return true;
		}

		var target = players.First( x => x.SteamId == request.Target.SteamId );
		if ( target != caller && !RankSystem.CanTarget( caller.SteamId, target.SteamId ) )
		{
			caller.ChatError( Prefix + "Ce joueur a un rang supérieur au vôtre." );
			return true;
		}

		var inventory = target.GetComponent<InventoryComponent>();
		if ( !inventory.IsValid() || !inventory.Give( request.Item.Id, request.Quantity ) )
		{
			caller.ChatError( Prefix + $"Don refusé : inventaire indisponible, plein ou trop lourd ({request.Target.Name})." );
			return true;
		}

		var done = $"{request.Quantity}x {request.Item.Label} donné à {request.Target.Name}.";
		caller.ChatSuccess( Prefix + done );
		if ( target != caller ) target.ChatInfo( Prefix + $"Vous avez reçu {request.Quantity}x {request.Item.Label}." );
		Log.Info( $"[inventory] /giveitem par {caller.SteamId} vers {target.SteamId} : {request.Item.Id} x{request.Quantity}" );
		return true;
	}
}
