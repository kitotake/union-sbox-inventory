using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

/// <summary>Objet jeté au sol. La touche Utiliser le range dans l'inventaire de celui qui le ramasse.</summary>
public class UixWorldItem : Component, Component.IPressable
{
	public const float Reach = 180f;

	[Sync( SyncFlags.FromHost )] public string Label { get; set; }
	[Sync( SyncFlags.FromHost )] public int Count { get; set; }

	// Connus du serveur seulement : le joueur ne peut pas choisir ce qu'il ramasse.
	UixBag _item;

	public void Fill( UixBag item )
	{
		_item = item;
		_item.Target = GameObject;
		Label = item.Slots[0].Label;
		Count = item.Slots[0].Count;
	}

	protected override void OnUpdate()
	{
		if ( Networking.IsHost && (_item == null || _item.Gone) ) GameObject.Destroy();
	}

	public bool CanPress( Component.IPressable.Event e ) => true;

	public bool Press( Component.IPressable.Event e )
	{
		AskTake();
		return true;
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		return new Component.IPressable.Tooltip( UixText.Translate( Count > 1 ? $"{Label} x{Count}" : Label, false ), "inventory_2", "Ramasser" );
	}

	[Rpc.Host]
	public void AskTake()
	{
		var service = Scene.GetAllComponents<UixService>().FirstOrDefault( x => x.Host != null );
		if ( service.IsValid() ) TakeBy( service.Host, UixService.IdOf( Rpc.Caller ), RealTime.Now );
	}

	/// <summary>Serveur : l'objet ne disparaît du monde qu'une fois enregistré chez le joueur.</summary>
	public void TakeBy( UixHost host, long steamId, double now )
	{
		if ( _item == null || _item.Gone || !host.CanReach( steamId, GameObject ) ) return;
		if ( host.PickUpItem( steamId, _item, now ) ) GameObject.Destroy();
	}
}


/// <summary>Sac à dos au sol, avec son contenu. La touche Utiliser l'ouvre pour le fouiller.</summary>
public class UixWorldBag : Component, Component.IPressable
{
	[Sync( SyncFlags.FromHost )] public string Label { get; set; }

	// Connu du serveur seulement : le contenu n'est envoyé qu'à celui qui fouille.
	UixBag _bag;

	public void Fill( UixBag bag )
	{
		_bag = bag;
		_bag.Target = GameObject;
		Label = bag.Tier.Label;
	}

	protected override void OnUpdate()
	{
		// La durée de vie est tenue par UixGroundBags. Détruit pour une autre raison, le sac est recréé.
		if ( Networking.IsHost && (_bag == null || _bag.Gone) ) GameObject.Destroy();
	}

	public bool CanPress( Component.IPressable.Event e ) => true;

	public bool Press( Component.IPressable.Event e )
	{
		AskOpen();
		return true;
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		return new Component.IPressable.Tooltip( Label, "backpack", "Fouiller" );
	}

	[Rpc.Host]
	public void AskOpen()
	{
		var service = Scene.GetAllComponents<UixService>().FirstOrDefault( x => x.Host != null );
		if ( service.IsValid() && _bag != null ) service.Host.OpenBag( UixService.IdOf( Rpc.Caller ), _bag, RealTime.Now );
	}
}


/// <summary>Vendeur. Le corps et les vêtements sont créés par chaque joueur ; le serveur n'envoie que la position.</summary>
public class UixSeller : Component, Component.IPressable
{
	[Sync( SyncFlags.FromHost )] public bool Black { get; set; }

	GameObject _body;

	// Le même corps que les joueurs DXRP. Les classes de vêtements de s&box sont refusées à un script : on attache leurs modèles.
	static List<string> Outfit() => new List<string>
	{
		"models/citizen_clothes/shirt/flannel_shirt/models/flannel_shirt_m_human.vmdl",
		"models/citizen_clothes/vest/chefs_apron/models/chefs_apron_m_human.vmdl",
		"models/citizen_clothes/trousers/jeans/models/jeans_black_m_human.vmdl",
		"models/citizen_clothes/shoes/boots/models/boots_m_human.vmdl",
		"models/citizen_clothes/hat/flatcap/models/flatcap_m_human.vmdl",
		"models/citizen_clothes/hair/moustache/models/moustache_m_human.vmdl"
	};

	static List<string> BlackOutfit() => new List<string>
	{
		"models/citizen_clothes/jacket/hoodie/models/hoodie_black_m_human.vmdl",
		"models/citizen_clothes/trousers/cargopants/models/cargo_pants_m_human.vmdl",
		"models/citizen_clothes/shoes/boots/models/boots_m_human.vmdl",
		"models/citizen_clothes/hat/beanie/models/beanie_m_human.vmdl",
		"models/citizen_clothes/hat/bandana_mask/models/bandana_mask_m_human.vmdl"
	};

	protected override void OnStart()
	{
		if ( Networking.IsDedicatedServer ) return;
		_body = new GameObject( true, "Corps" );
		_body.NetworkMode = NetworkMode.Never;
		_body.SetParent( GameObject, false );
		var body = _body.Components.Create<SkinnedModelRenderer>();
		body.Model = Model.Load( "models/citizen_human/human.vmdl" );
		body.Set( "b_grounded", true );
		// Parties du corps cachées par les vêtements : sinon la peau passe au travers.
		foreach ( var part in new[] { "Chest", "Legs", "Feet" } ) body.SetBodyGroup( part, 1 );
		foreach ( var path in Black ? BlackOutfit() : Outfit() )
		{
			var piece = new GameObject( true, "Vêtement" );
			piece.SetParent( _body, false );
			var renderer = piece.Components.Create<SkinnedModelRenderer>();
			renderer.Model = Model.Load( path );
			renderer.BoneMergeTarget = body;
		}
	}

	protected override void OnDestroy()
	{
		if ( _body.IsValid() ) _body.Destroy();
	}

	public bool CanPress( Component.IPressable.Event e ) => true;

	public bool Press( Component.IPressable.Event e )
	{
		AskOpen();
		return true;
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		return new Component.IPressable.Tooltip( Black ? "Marché noir" : "Vendeur", "storefront", "Acheter" );
	}

	[Rpc.Host]
	public void AskOpen()
	{
		var service = Scene.GetAllComponents<UixService>().FirstOrDefault( x => x.Host != null );
		if ( service.IsValid() ) service.Host.OpenShop( UixService.IdOf( Rpc.Caller ), GameObject, RealTime.Now );
	}
}


/// <summary>Coffre placé par un administrateur. Le serveur sait lequel c'est et vérifie l'accès.</summary>
public class UixWorldChest : Component, Component.IPressable
{
	[Sync( SyncFlags.FromHost )] public string Label { get; set; }

	public bool CanPress( Component.IPressable.Event e ) => true;

	public bool Press( Component.IPressable.Event e )
	{
		AskOpen();
		return true;
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		return new Component.IPressable.Tooltip( UixText.Translate( Label, false ), "inventory_2", "Ouvrir" );
	}

	[Rpc.Host]
	public void AskOpen()
	{
		var service = Scene.GetAllComponents<UixService>().FirstOrDefault( x => x.Host != null );
		if ( service.IsValid() ) service.Host.OpenChest( UixService.IdOf( Rpc.Caller ), GameObject, RealTime.Now );
	}
}
