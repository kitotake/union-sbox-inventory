using Dxura.RP.Game;
using Dxura.RP.Game.Addons;

/// <summary>
/// Masque la barre d'équipement DXRP (en haut de l'écran) avec son propre réglage d'affichage.
/// Les touches 1 à 9 continuent de fonctionner. Supprimez ce fichier pour la réafficher.
/// </summary>
[AddonService]
public sealed class UnionHideLoadoutBar : Component
{
	protected override void OnUpdate()
	{
		// Réappliqué en continu : DXRP recrée sa configuration quand le serveur la synchronise.
		var config = Config.Current;
		if ( config != null && config.Game != null && config.Game.LoadoutHudEnabled )
		{
			config.Game.LoadoutHudEnabled = false;
		}
	}
}
