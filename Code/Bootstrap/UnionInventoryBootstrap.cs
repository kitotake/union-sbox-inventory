using System.Linq;
using Sandbox;

namespace UnionInventory;

/// <summary>
/// Initialise l'inventaire en C#, sans passer par un script Breen :
/// un InventoryComponent par joueur (hôte) et une interface par machine.
/// </summary>
public sealed class UnionInventoryBootstrap : GameObjectSystem<UnionInventoryBootstrap>
{
	bool _announced;

	public UnionInventoryBootstrap( Scene scene ) : base( scene )
	{
		Listen( Stage.StartUpdate, 0, Tick, "UnionInventoryBootstrap" );
	}

	void Tick()
	{
		if ( Scene.IsEditor ) return;
		var players = Scene.GetAllComponents<PlayerController>().ToList();
		if ( players.Count == 0 ) return;

		if ( !_announced )
		{
			_announced = true;
			// DXRP utilise aussi les chiffres : la barre Union les prend, Alt + chiffre reste à DXRP.
			if ( Sandbox.Game.Ident?.Contains( "dxura" ) == true )
				InventoryComponent.SharedDigitKeys = true;
			Log.Info( "[Union Inventory] système C# actif" );
			// Sous DXRP, le scan attend le mode de jeu (DxrpItemBridge).
			if ( Networking.IsHost && Sandbox.Game.Ident?.Contains( "dxura" ) != true ) ItemAdmin.TryScan();
		}

		if ( Networking.IsHost )
		{
			foreach ( var player in players )
			{
				var go = player.GameObject;
				if ( Networking.IsActive && go.Network.Owner == null ) continue;
				var inventory = go.Components.Get<InventoryComponent>( FindMode.EverythingInSelf );
				if ( !inventory.IsValid() )
				{
					inventory = go.Components.Create<InventoryComponent>();
					if ( Networking.IsActive ) go.Network.Refresh();
					Log.Info( $"[Union Inventory] composant ajouté à {go.Name}" );
				}
				var owner = go.Network.Owner ?? Connection.Local;
				if ( owner != null ) inventory.EnsurePlayerCharacter( (long)owner.SteamId );
			}
		}

		if ( Application.IsDedicatedServer ) return;
		var ui = Scene.GetAllObjects( true ).FirstOrDefault( x => x.Name == "Union Inventory UI" );
		if ( !ui.IsValid() )
		{
			ui = new GameObject( true, "Union Inventory UI" );
			ui.NetworkMode = NetworkMode.Never;
		}
		if ( !ui.Components.Get<ScreenPanel>().IsValid() ) ui.Components.Create<ScreenPanel>().ZIndex = 100;
		if ( !ui.Components.Get<InventoryPanel>().IsValid() )
			ui.Components.Create<InventoryPanel>();
		if ( !ui.Components.Get<ItemAdminPanel>().IsValid() )
			ui.Components.Create<ItemAdminPanel>();
	}
}
