using Dxura.RP.Game.Addons;

// Breen creates this service when the DXRP addon is loaded.
[AddonService]
public sealed class UnionInventoryService : Component
{
    protected override void OnStart()
    {
        Log.Info( "[Union Inventory] DXRP addon loaded" );
    }
}
