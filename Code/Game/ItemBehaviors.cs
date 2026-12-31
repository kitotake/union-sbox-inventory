using Sandbox;

namespace UnionInventory;

/// <summary>
/// Comportement des objets d'un fournisseur, à implémenter sur la même classe que
/// <see cref="IInventoryItemProvider"/>. Toutes les méthodes sont appelées sur l'hôte.
/// </summary>
public interface IInventoryItemBehavior
{
	/// <summary>Vérification sans effet, faite avant de retirer quoi que ce soit.</summary>
	bool CanUse( InventoryComponent inventory, ItemStack item );
	/// <summary>Applique l'effet. false : rien n'a été fait, l'objet est rendu.</summary>
	bool Use( InventoryComponent inventory, ItemStack item );
	/// <summary>Modèle de l'objet posé au sol, ou null pour le modèle générique.</summary>
	Model WorldModel( string itemId ) => null;
}
