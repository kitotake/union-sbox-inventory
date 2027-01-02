using System;
using System.Collections.Generic;

// Données de l'inventaire Union, version scripts (.csx).
// Breen refuse les record, les struct et les propriétés init : de simples classes suffisent.

/// <summary>Un objet rangé dans une case.</summary>
public class UixStack
{
	public string Id { get; set; }
	public string Label { get; set; }
	public int Count { get; set; } = 1;
	/// <summary>État propre à l'objet (munitions, apparence...), en JSON.</summary>
	public string Data { get; set; }
	/// <summary>Copie indépendante, pour annuler ou diviser une pile.</summary>
	public UixStack Copy( int count ) => new UixStack { Id = Id, Label = Label, Count = count, Data = Data, StoredUtc = StoredUtc, StoredBy = StoredBy };
	public bool Matches( UixStack other ) => other != null && other.Id == Id && other.Data == Data;

	/// <summary>Date de rangement d'une arme venue de DXRP (ticks UTC). Sert à écarter les doublons d'instantané.</summary>
	public long StoredUtc { get; set; }
	/// <summary>Joueur qui a rangé cette arme : c'est à lui que DXRP pourrait la rendre.</summary>
	public long StoredBy { get; set; }
}

/// <summary>Zones de l'inventaire. Des entiers simples : ils passent tels quels sur le réseau.</summary>
public static class UixArea
{
	public const int Hands = 0;
	public const int Pocket = 1;
	public const int Pack = 2;
	/// <summary>Sac posé au sol en train d'être fouillé, ou coffre ouvert.</summary>
	public const int Ground = 3;
}

/// <summary>Modèle de sac. Mêmes valeurs que BackpackDefinition dans la version C#.</summary>
public class UixPackTier
{
	public string Id { get; set; }
	public string Label { get; set; }
	public int Slots { get; set; }
	public int MaxWeight { get; set; }
	/// <summary>Objet qui équipe ce sac.</summary>
	public string ItemId { get; set; }
}

public static class UixPacks
{
	public const string Basic = "basic";
	public const int MaxSlots = 24;

	public static List<UixPackTier> All() => new List<UixPackTier>
	{
		new UixPackTier { Id = Basic, Label = "Sac de base", Slots = 6, MaxWeight = 15000, ItemId = "backpack" },
		new UixPackTier { Id = "improved", Label = "Sac amélioré", Slots = 12, MaxWeight = 25000, ItemId = "backpack_improved" },
		new UixPackTier { Id = "premium", Label = "Sac premium", Slots = MaxSlots, MaxWeight = 40000, ItemId = "backpack_premium" }
	};

	/// <summary>null si ce modèle n'existe pas.</summary>
	public static UixPackTier Find( string id )
	{
		foreach ( var tier in All() ) if ( tier.Id == id ) return tier;
		return null;
	}
}

/// <summary>Sac tombé au sol avec son contenu, ou contenu d'un coffre. N'existe que sur le serveur.</summary>
public class UixBag
{
	/// <summary>Joueur à qui le sac appartenait.</summary>
	public long Owner;
	public UixPackTier Tier;
	public UixStack[] Slots;
	/// <summary>Ramassé ou détruit : plus personne ne peut le fouiller.</summary>
	public bool Gone;
	public Sandbox.GameObject Target;
	/// <summary>Nom de la sauvegarde du coffre ou du sac au sol.</summary>
	public string Key;
	/// <summary>Coffre ouvert. null pour un sac au sol.</summary>
	public UixChestSpot Chest;
	/// <summary>Sac au sol : où il a été posé, et quand il disparaît.</summary>
	public UixSellerSpot Place;
	/// <summary>Objet ou arme posé seul : une seule case, et pas de type de sac.</summary>
	public bool Item;
	/// <summary>Moment où il a été posé ou recréé. -1 : pas encore compté.</summary>
	public double Since = -1;
	public double NextTry;

	/// <summary>Écrit à la place du type de sac dans la sauvegarde d'un objet seul.</summary>
	public const string ItemTier = "item";

	public UixChestSave ToSave()
	{
		if ( Chest != null ) return new UixChestSave { Slots = Slots };
		return new UixChestSave { Slots = Gone ? new UixStack[Slots.Length] : Slots, Tier = Item ? ItemTier : Tier.Id, Owner = Owner, Place = Place, Gone = Gone };
	}
}

/// <summary>Rareté, de 0 à 4. Mêmes niveaux que DXRP.</summary>
public static class UixRarity
{
	public const int Count = 5;
	public static string Name( int rarity ) => rarity == 1 ? "Peu commun" : rarity == 2 ? "Rare" : rarity == 3 ? "Épique" : rarity == 4 ? "Légendaire" : "Commun";
}

/// <summary>Réglage d'un objet fait dans F7.</summary>
public class UixInfo
{
	public int Rarity { get; set; }
	public bool Illegal { get; set; }
}

/// <summary>Vendeur posé sur une carte par un administrateur.</summary>
public class UixSellerSpot
{
	public string Id { get; set; }
	public string Map { get; set; }
	public float X { get; set; }
	public float Y { get; set; }
	public float Z { get; set; }
	public float Yaw { get; set; }
	/// <summary>Marché noir : vend seulement les articles du marché noir, contre du liquide ou de l'argent sale.</summary>
	public bool Black { get; set; }
}

/// <summary>Contenu de shop.json : prix modifiés dans F7 et vendeurs de toutes les cartes.</summary>
public class UixShopFile
{
	/// <summary>Prix par objet, 0 pour ne pas le vendre. Un objet absent garde son prix de départ.</summary>
	public Dictionary<string, int> Prices { get; set; } = new Dictionary<string, int>();
	public List<UixSellerSpot> Sellers { get; set; } = new List<UixSellerSpot>();
}

/// <summary>Un article de l'étal.</summary>
public class UixOffer
{
	public UixSlot Item { get; set; }
	public int Price { get; set; }
	/// <summary>Quantité maximale par achat.</summary>
	public int Max { get; set; }
}

/// <summary>Étal du vendeur devant lequel se tient le joueur, et ce qu'il peut dépenser.</summary>
public class UixShopView
{
	public List<UixOffer> Offers { get; set; } = new List<UixOffer>();
	/// <summary>Billets de l'inventaire et portefeuille DXRP.</summary>
	public long Cash { get; set; }
	public long Bank { get; set; }
	/// <summary>Marché noir : la banque est refusée, l'argent sale accepté.</summary>
	public bool Black { get; set; }
	public long Dirty { get; set; }
}

/// <summary>Caractéristiques d'un objet. Le poids est en grammes.</summary>
public class UixItem
{
	public string Id { get; set; }
	public string Label { get; set; }
	public string Description { get; set; } = "";
	public string Icon { get; set; } = "";
	public string Category { get; set; } = "Objet";
	public int MaxStack { get; set; } = 1;
	public int Weight { get; set; }
	public bool Usable { get; set; }
	public bool CanSplit { get; set; }
	public bool ConsumeOnUse { get; set; } = true;
	/// <summary>Modèle de sac que cet objet équipe, sinon null.</summary>
	public string PackTier { get; set; }
	public bool EquipsPack => PackTier != null;
	/// <summary>Vendu seulement au marché noir.</summary>
	public bool BlackMarket { get; set; }
	public int Rarity { get; set; }
	public bool Illegal { get; set; }
	public bool IsWeapon { get; set; }
	/// <summary>Prix de départ chez le vendeur, 0 s'il ne le propose pas. -1 : ne se vend jamais (argent, carte, armes).</summary>
	public int Price { get; set; } = -1;
	/// <summary>Module qui a déclaré cet objet. Vide : l'inventaire lui-même.</summary>
	public string Module { get; set; } = "";
}

/// <summary>
/// Objets Union. Mêmes valeurs que les fichiers Assets/items/*.item de la version C# : ce type de
/// ressource est défini en C#, il n'existe donc pas dans un addon publié.
/// </summary>
public class UixCatalog
{
	// Breen refuse un champ static modifiable, mais le contenu d'une liste peut changer.
	static readonly List<UixItem> Declared = new List<UixItem>();

	static readonly UixCatalog Shared = new UixCatalog();

	readonly List<UixItem> _own = new List<UixItem>();

	/// <summary>Pour les autres modules : l'objet de ce nom, ou null. Évite de recréer un catalogue à chaque recherche.</summary>
	public static UixItem Lookup( string id ) => Shared.Find( id );

	/// <summary>Objets Union, puis ceux des autres modules.</summary>
	public List<UixItem> Items
	{
		get
		{
			var all = new List<UixItem>( _own );
			all.AddRange( Declared );
			return all;
		}
	}

	/// <summary>
	/// Porte d'entrée des autres modules : ajoute un objet, ou met à jour celui que le même module avait déclaré. À appeler
	/// chez le serveur et chez chaque joueur, et de temps en temps : un rechargement de script vide cette liste.
	/// L'icône est livrée par le module. null : accepté. Sinon, la raison du refus.
	/// </summary>
	public static string Declare( string module, UixItem item )
	{
		if ( string.IsNullOrWhiteSpace( module ) || item == null ) return "Module ou objet absent.";
		if ( !IsId( item.Id ) ) return "Identifiant : lettres minuscules sans accent, chiffres et « _ », 40 au plus.";
		if ( string.IsNullOrWhiteSpace( item.Label ) ) return "Il faut un nom.";
		if ( item.IsWeapon || item.EquipsPack ) return "Ni arme ni sac.";
		if ( item.MaxStack < 1 || item.Weight < 0 ) return "Pile ou poids impossible.";
		foreach ( var own in Shared._own ) if ( own.Id == item.Id ) return $"« {item.Id} » est déjà un objet de l'inventaire.";
		item.Module = module;
		for ( int i = 0; i < Declared.Count; i++ )
		{
			if ( Declared[i].Id != item.Id ) continue;
			if ( Declared[i].Module != module ) return $"« {item.Id} » est déjà déclaré par {Declared[i].Module}.";
			Declared[i] = item;
			return null;
		}
		Declared.Add( item );
		return null;
	}

	static bool IsId( string id )
	{
		if ( string.IsNullOrEmpty( id ) || id.Length > 40 ) return false;
		foreach ( char c in id ) if ( !((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_') ) return false;
		return true;
	}

	public UixCatalog()
	{
		foreach ( var tier in UixPacks.All() )
		{
			var bag = Add( tier.ItemId, tier.Label, $"Sac à dos de {tier.Slots} places, jusqu'à {tier.MaxWeight / 1000} kg.", "Équipement", 1, 1000, true );
			bag.PackTier = tier.Id;
			bag.Icon = "icons/backpack.png";
			bag.Rarity = tier.Id == "premium" ? 4 : tier.Id == "improved" ? 2 : 0;
			// Prix de BackpackDefinition dans la version C#.
			bag.Price = tier.Id == "premium" ? 30000 : tier.Id == "improved" ? 8000 : 1000;
		}
		Add( "bread", "Pain", "Une miche de pain.", "Nourriture", 5, 300, true ).Price = 15;
		Add( "firstaid", "Trousse de soin", "Une trousse de premiers soins.", "Médecine", 5, 800, true ).Price = 150;
		Add( "keys", "Clés", "Un trousseau de clés.", "Accessoire", 1, 80, false ).Price = 0;
		Add( "phone", "Téléphone", "Un téléphone portable.", "Appareil", 1, 180, false ).Price = 500;
		Add( "radio", "Radio", "Une radio portative.", "Appareil", 1, 450, false ).Price = 300;
		Add( "water", "Eau", "Une bouteille d’eau potable.", "Boisson", 10, 500, true ).Price = 10;
		// Objets de l'addon union-sbox-bank, qui fournit leurs icônes. Sans eux, la banque garde l'argent de son côté.
		Add( "cash", "Argent liquide", "Billets utilisés pour les paiements et les dépôts à la banque.", "Argent", 100000, 0, false ).Usable = false;
		var dirty = Add( "dirty_money", "Argent sale", "Butin illégal. À faire blanchir avant de pouvoir l’utiliser à la banque.", "Argent", 100000, 0, false );
		dirty.Usable = false;
		dirty.Illegal = true;
		Add( "bankcard", "Carte bancaire", "Nécessaire pour utiliser les distributeurs Union Bank.", "Banque", 1, 5, false ).Usable = false;
		// Accessoires de l'addon union_sbox_weapons, qui fournit leurs icônes et les monte sur les armes.
		Accessory( "up9_chargeur_long", "Chargeur long UP-9", "20 coups au lieu de 13. Se monte sur le pistolet Union UP-9.", 180, 2500 );
	}

	void Accessory( string id, string label, string description, int weight, int price )
	{
		var item = Add( id, label, description, "Accessoire", 5, weight, false );
		item.Usable = false;
		item.Illegal = true;
		item.BlackMarket = true;
		item.Price = price;
	}

	UixItem Add( string id, string label, string description, string category, int maxStack, int weight, bool consumed )
	{
		var item = new UixItem
		{
			Id = id, Label = label, Description = description, Category = category, Icon = $"icons/{id}.png",
			MaxStack = maxStack, Weight = weight, Usable = true, CanSplit = maxStack > 1, ConsumeOnUse = consumed
		};
		_own.Add( item );
		return item;
	}

	public UixItem Find( string id )
	{
		foreach ( var item in _own ) if ( item.Id == id ) return item;
		foreach ( var item in Declared ) if ( item.Id == id ) return item;
		return null;
	}
}

/// <summary>Contenu sauvegardé d'un joueur.</summary>
public class UixSave
{
	/// <summary>Version 1 : mains seulement. Version 2 : poches et sac à dos.</summary>
	public const int CurrentVersion = 2;
	public int Version { get; set; } = CurrentVersion;
	public long SteamId { get; set; }
	public UixStack[] Hands { get; set; }
	public UixStack[] Pocket { get; set; }
	/// <summary>null : le joueur n'a pas de sac.</summary>
	public UixStack[] Pack { get; set; }
	/// <summary>Modèle du sac porté. Absent d'une ancienne sauvegarde : sac de base.</summary>
	public string PackTier { get; set; }
	/// <summary>Case dont l'arme est en main, -1 sinon. L'arme reste dans sa case.</summary>
	public int Drawn { get; set; } = -1;
}

/// <summary>Contenu sauvegardé d'un coffre ou d'un sac au sol.</summary>
public class UixChestSave
{
	public int Version { get; set; } = 1;
	public UixStack[] Slots { get; set; }
	// Sac au sol seulement.
	public string Tier { get; set; }
	public long Owner { get; set; }
	public UixSellerSpot Place { get; set; }
	/// <summary>Déjà pris par un joueur : ce fichier n'attend que d'être effacé.</summary>
	public bool Gone { get; set; }
}

/// <summary>Échange entre un joueur et un coffre, rejoué en entier après une coupure.</summary>
public class UixPending
{
	public long SteamId { get; set; }
	public string Save { get; set; }
	public string Key { get; set; }
	public string Chest { get; set; }
	public ulong Checksum { get; set; }
}

/// <summary>Une des deux copies de sauvegarde.</summary>
public class UixSaveCopy
{
	public long Sequence { get; set; }
	public string Data { get; set; }
	public ulong Checksum { get; set; }
}

/// <summary>Une case remplie, telle que le joueur la voit.</summary>
public class UixSlot
{
	public string Id { get; set; }
	public string Label { get; set; }
	public string Description { get; set; }
	public string Icon { get; set; }
	public string Category { get; set; }
	public int Count { get; set; }
	public int MaxStack { get; set; }
	public int Weight { get; set; }
	public bool Usable { get; set; }
	public bool CanSplit { get; set; }
	public int Rarity { get; set; }
	public bool Illegal { get; set; }
}

/// <summary>Ce que le serveur montre à un joueur de son propre inventaire.</summary>
public class UixView
{
	public bool Ready { get; set; }
	public string Notice { get; set; }
	public int Revision { get; set; }
	public int Drawn { get; set; } = -1;
	public UixSlot[] Hands { get; set; }
	public UixSlot[] Pocket { get; set; }
	/// <summary>null : pas de sac.</summary>
	public UixSlot[] Pack { get; set; }
	/// <summary>Charge des mains et des poches, soumises à une seule limite.</summary>
	public int Weight { get; set; }
	public int MaxWeight { get; set; }
	public int PackWeight { get; set; }
	public int PackMaxWeight { get; set; }
	public string PackLabel { get; set; }
	/// <summary>Contenu du sac fouillé, null si aucun.</summary>
	public UixSlot[] Ground { get; set; }
	public string GroundLabel { get; set; }
	/// <summary>Le contenu montré est celui d'un coffre, et non d'un sac.</summary>
	public bool GroundIsChest { get; set; }
	public int GroundWeight { get; set; }
	public int GroundMaxWeight { get; set; }
	/// <summary>Étal du vendeur, null si le joueur n'est chez aucun.</summary>
	public UixShopView Shop { get; set; }
	/// <summary>Dernière demande du joueur traitée, et sa réponse.</summary>
	public int Ack { get; set; }
	public string Message { get; set; }
}

/// <summary>Une ligne du panel F7.</summary>
public class UixAdminPlayer
{
	public long SteamId { get; set; }
	public string Name { get; set; }
	public string State { get; set; }
	public int Used { get; set; }
	public int Total { get; set; }
	public string Drawn { get; set; }
}

/// <summary>Un objet réglable dans F7.</summary>
public class UixAdminItem
{
	public string Id { get; set; }
	public string Label { get; set; }
	public int Rarity { get; set; }
	public bool Illegal { get; set; }
	/// <summary>0 : pas en vente. -1 : ne peut pas l'être.</summary>
	public int Price { get; set; }
}

/// <summary>Un vendeur de la carte, dans F7.</summary>
public class UixAdminSeller
{
	public string Id { get; set; }
	public bool Black { get; set; }
	public string Distance { get; set; }
}

/// <summary>Un coffre de la carte, dans F7.</summary>
public class UixAdminChest
{
	public string Id { get; set; }
	public string Label { get; set; }
	public string Distance { get; set; }
	public int Access { get; set; }
	public List<string> JobIds { get; set; } = new List<string>();
	public bool Removed { get; set; }
}

/// <summary>Contenu de ground.json : réglages des sacs et des objets au sol, modifiés dans F7.</summary>
public class UixGroundFile
{
	public const int MaxMinutes = 1440;

	public int BagMinutes { get; set; } = 10;
	public int ItemMinutes { get; set; } = 5;
	/// <summary>Remis au sol après un redémarrage du serveur.</summary>
	public bool KeepBags { get; set; } = true;
	public bool KeepItems { get; set; } = true;

	public static bool IsValid( int minutes ) => minutes >= 1 && minutes <= MaxMinutes;
}

public class UixAdminView
{
	public bool Allowed { get; set; }
	public string Notice { get; set; }
	public List<UixAdminPlayer> Players { get; set; } = new List<UixAdminPlayer>();
	public List<UixAdminItem> Items { get; set; } = new List<UixAdminItem>();
	public List<UixAdminSeller> Sellers { get; set; } = new List<UixAdminSeller>();
	public List<UixAdminChest> Chests { get; set; } = new List<UixAdminChest>();
	public UixGroundFile Ground { get; set; } = new UixGroundFile();
	/// <summary>Sacs et objets au sol sur cette carte.</summary>
	public int GroundBags { get; set; }
	public int GroundItems { get; set; }
	public List<UixJob> Jobs { get; set; } = new List<UixJob>();
}

/// <summary>Rafale de 10 demandes, puis 5 par seconde.</summary>
public class UixRateLimiter
{
	double _tokens = 10;
	double _last;

	public bool TryTake( double now )
	{
		_tokens = Math.Min( 10.0, _tokens + Math.Max( 0.0, now - _last ) * 5.0 );
		_last = now;
		if ( _tokens < 1 ) return false;
		_tokens -= 1;
		return true;
	}
}
