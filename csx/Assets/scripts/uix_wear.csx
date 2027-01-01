using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;
using Dxura.RP.Game;

/// <summary>Apparence des sacs, la même au sol et sur le dos.</summary>
public static class UixPackLook
{
	public const string ModelPath = "models/clothing/community/tactical_backpack/tactical_backpack_male.vmdl";

	public static Color Tint( string tier ) => tier == "premium" ? new Color( 1f, 0.72f, 0.35f ) : tier == "improved" ? new Color( 0.5f, 0.72f, 1f ) : Color.White;
}

/// <summary>Sacs portés. Le serveur publie qui porte quoi ; chaque écran accroche les modèles de son côté.</summary>
public class UixWornPacks
{
	readonly Dictionary<Player, SkinnedModelRenderer> _worn = new Dictionary<Player, SkinnedModelRenderer>();
	Dictionary<long, string> _tiers = new Dictionary<long, string>();
	string _read = "";

	/// <summary>« identifiant:modèle;identifiant:modèle ». Ce qui est illisible est ignoré.</summary>
	public static Dictionary<long, string> Parse( string text )
	{
		var tiers = new Dictionary<long, string>();
		foreach ( var entry in (text ?? "").Split( ';' ) )
		{
			var parts = entry.Split( ':' );
			if ( parts.Length == 2 && long.TryParse( parts[0], out var steamId ) && UixPacks.Find( parts[1] ) != null ) tiers[steamId] = parts[1];
		}
		return tiers;
	}

	/// <summary>À appeler à chaque image, sur une machine qui a un écran.</summary>
	public void Update( Scene scene, string text )
	{
		if ( text != _read )
		{
			_read = text;
			_tiers = Parse( text );
		}
		// Un joueur parti emporte son modèle : il ne reste qu'à l'oublier.
		foreach ( var gone in _worn.Keys.Where( x => !x.IsValid() ).ToList() ) _worn.Remove( gone );
		foreach ( var player in scene.GetAllComponents<Player>() ) Show( player );
		StripCorpses( scene );
	}

	/// <summary>DXRP recopie sur le cadavre tout ce que le corps portait. Le sac, lui, est tombé à côté. Un joueur assommé garde le sien.</summary>
	static void StripCorpses( Scene scene )
	{
		foreach ( var corpse in scene.GetAllComponents<DeadBody>().ToList() )
			foreach ( var copy in corpse.GameObject.Children.Where( x => x.Name == ObjectName ).ToList() ) copy.Destroy();
	}

	const string ObjectName = "Sac Union";

	void Show( Player player )
	{
		_worn.TryGetValue( player, out var pack );
		var body = player.Renderer;
		// À la mort, le sac tombe au sol : il ne doit pas rester sur le dos.
		if ( player.IsDead || !body.IsValid() || body.Model == null || !long.TryParse( player.SteamId.ToString(), out var steamId )
			|| !_tiers.TryGetValue( steamId, out var tier ) )
		{
			if ( pack.IsValid() ) pack.GameObject.Destroy();
			_worn.Remove( player );
			return;
		}
		if ( !pack.IsValid() || pack.BoneMergeTarget != body )
		{
			if ( pack.IsValid() ) pack.GameObject.Destroy();
			var worn = new GameObject( true, ObjectName );
			worn.NetworkMode = NetworkMode.Never;
			worn.SetParent( body.GameObject, false );
			pack = worn.Components.Create<SkinnedModelRenderer>();
			pack.Model = Model.Load( UixPackLook.ModelPath );
			pack.BoneMergeTarget = body;
			_worn[player] = pack;
		}
		pack.Tint = UixPackLook.Tint( tier );
		// Corps caché par DXRP (assommé, véhicule) : le sac ne flotte pas tout seul.
		pack.Enabled = body.Enabled;
		// À la première personne, son propre sac ne fait que de l'ombre : il passerait devant la vue.
		bool own = player == Player.Local && !player.Controller.ThirdPerson;
		pack.RenderType = own ? ModelRenderer.ShadowRenderType.ShadowsOnly : ModelRenderer.ShadowRenderType.On;
	}

	public void Clear()
	{
		foreach ( var pack in _worn.Values ) if ( pack.IsValid() ) pack.GameObject.Destroy();
		_worn.Clear();
	}
}
