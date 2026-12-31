using System.Linq;
using Sandbox;

namespace UnionInventory;

/// <summary>
/// Initialise l'inventaire en C#, sans passer par un script Breen :
/// un InventoryComponent par joueur (hôte) et une interface par machine.
/// </summary>
public sealed class UnionInventoryBootstrap : GameObjectSystem<UnionInventoryBootstrap>
{
	// ESSAI UNIQUEMENT : inventaire ouvert sans personnage, rien n'est sauvegardé pour le joueur.
	// Mettre à false dès qu'un système de personnages appelle SwitchCharacter.
	const bool TestWithoutCharacter = true;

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
			// DXRP utilise déjà les chiffres : sous DXRP, la barre Union demande Alt.
			if ( Sandbox.Game.Ident?.Contains( "dxura" ) == true )
				InventoryComponent.HotbarModifier = "alt";
			Log.Info( "[Union Inventory] système C# actif" );
			if ( Networking.IsHost ) ItemAdmin.TryScan();
		}

		if ( Networking.IsHost )
		{
			foreach ( var player in players )
			{
				var go = player.GameObject;
				if ( go.Components.Get<InventoryComponent>( FindMode.EverythingInSelf ).IsValid() ) continue;
				if ( Networking.IsActive && go.Network.Owner == null ) continue;
				var inventory = go.Components.Create<InventoryComponent>();
				if ( TestWithoutCharacter ) inventory.RequireCharacter = false;
				if ( Networking.IsActive ) go.Network.Refresh();
				Log.Info( $"[Union Inventory] composant ajouté à {go.Name}" );
			}
		}

		if ( Application.IsDedicatedServer || Scene.GetAllComponents<InventoryPanel>().Any() ) return;
		var ui = Scene.GetAllObjects( true ).FirstOrDefault( x => x.Name == "Union Inventory UI" );
		if ( !ui.IsValid() )
		{
			ui = new GameObject( true, "Union Inventory UI" );
			ui.NetworkMode = NetworkMode.Never;
		}
		if ( !ui.Components.Get<ScreenPanel>().IsValid() ) ui.Components.Create<ScreenPanel>().ZIndex = 100;
		ui.Components.Create<InventoryPanel>();
		Log.Info( "[Union Inventory] interface créée" );
	}
}
