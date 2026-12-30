using System;
using Editor;
using Sandbox;

namespace UnionInventory.Tools;

internal static class UnionDxrpSceneMenu
{
    private static bool opening;

    [Menu( "Editor", "Tools/Union/Open DXRP scene" )]
    public static async void Open()
    {
        if ( opening ) return;
        opening = true;

        try
        {
            await Package.MountAsync( "dxura.rp", false );
            var scene = await SceneFile.LoadAsync( "scenes/union_dxrp.scene" );
            if ( scene is null )
            {
                Log.Error( "[Union] La scène DXRP est introuvable." );
                return;
            }

            EditorScene.OpenScene( scene );
        }
        catch ( Exception exception )
        {
            Log.Error( $"[Union] Ouverture de DXRP impossible : {exception.Message}" );
        }
        finally
        {
            opening = false;
        }
    }
}
