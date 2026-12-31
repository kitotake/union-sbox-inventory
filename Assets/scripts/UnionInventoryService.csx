using Dxura.RP.Game.Addons;
using Sandbox;

/// <summary>
/// Témoin de l'addon DXRP. L'initialisation de l'inventaire est faite en C#
/// (Code/Bootstrap/UnionInventoryBootstrap.cs) : un script Breen ne doit pas piloter ces classes.
/// </summary>
[AddonService]
public sealed class UnionInventoryService : Component
{
	protected override void OnStart()
	{
		Log.Info( "[Union Inventory] passerelle DXRP démarrée" );
	}
}
