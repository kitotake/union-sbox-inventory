using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

/// <summary>
/// Sacs et objets posés au sol, côté serveur. Chacun a sa sauvegarde, écrite en même temps que celle du joueur qui le pose, le fouille
/// ou le prend : après un arrêt ou un crash, il réapparaît à sa place avec son contenu.
/// </summary>
public class UixGroundBags
{
	public const string Prefix = "sol-";

	/// <summary>
	/// Réglages de F7. La durée de vie compte le serveur allumé seulement : elle repart de zéro après un redémarrage.
	/// </summary>
	public UixGroundFile Settings;
	readonly bool _readable;

	readonly UixGame _game;
	readonly List<UixBag> _bags = new List<UixBag>();
	bool _loaded;

	public UixGroundBags( UixGame game )
	{
		_game = game;
		var saved = UixStore.ReadGround();
		_readable = saved != null;
		Settings = saved ?? new UixGroundFile();
	}

	/// <summary>Change la durée et la conservation des sacs, ou des objets. Vaut aussi pour ce qui est déjà au sol.</summary>
	public bool Set( bool items, int minutes, bool keep )
	{
		if ( !_readable || !UixGroundFile.IsValid( minutes ) ) return false;
		var next = new UixGroundFile
		{
			BagMinutes = items ? Settings.BagMinutes : minutes, KeepBags = items ? Settings.KeepBags : keep,
			ItemMinutes = items ? minutes : Settings.ItemMinutes, KeepItems = items ? keep : Settings.KeepItems
		};
		if ( !UixStore.WriteGround( next ) ) return false;
		Settings = next;
		return true;
	}

	public int CountHere( bool items )
	{
		var map = _game.MapName();
		return _bags.Count( x => x.Item == items && x.Place.Map == map );
	}

	public static UixBag NewItem( long owner, UixStack stack, UixSellerSpot place ) =>
		new UixBag { Owner = owner, Item = true, Slots = new[] { stack }, Place = place, Key = Prefix + Guid.NewGuid().ToString( "N" ) };

	public static UixBag New( long owner, UixPackTier tier, UixStack[] slots, UixSellerSpot place ) =>
		new UixBag { Owner = owner, Tier = tier, Slots = slots, Place = place, Key = Prefix + Guid.NewGuid().ToString( "N" ) };

	/// <summary>À appeler une fois le sac enregistré. S'il ne peut pas apparaître tout de suite, Sync réessaie.</summary>
	public void Add( UixBag bag )
	{
		_bags.Add( bag );
		_game.SpawnBag( bag );
	}

	/// <summary>Recrée les sacs manquants de la carte et retire ceux dont le temps est écoulé.</summary>
	public void Sync( double now )
	{
		if ( !_loaded )
		{
			var saved = UixStore.ReadGroundBags();
			// Un échange interrompu attend encore : réessayer plus tard, plutôt que de lire un contenu dépassé.
			if ( saved == null ) return;
			_loaded = true;
			foreach ( var bag in saved.Where( x => _bags.All( y => y.Key != x.Key ) ) )
			{
				if ( bag.Item ? Settings.KeepItems : Settings.KeepBags ) _bags.Add( bag );
				else Forget( bag );
			}
		}
		var map = _game.MapName();
		foreach ( var bag in _bags.Where( x => x.Place.Map == map ).ToList() )
		{
			if ( bag.Since < 0 ) bag.Since = now;
			if ( now >= bag.Since + 60.0 * (bag.Item ? Settings.ItemMinutes : Settings.BagMinutes) ) { bag.Gone = true; Forget( bag ); continue; }
			if ( !_game.BagExists( bag ) && now >= bag.NextTry )
			{
				bag.NextTry = now + 10;
				_game.SpawnBag( bag );
			}
		}
	}

	/// <summary>Sac pris ou disparu : sa sauvegarde ne doit plus le faire revenir.</summary>
	public void Forget( UixBag bag )
	{
		_bags.Remove( bag );
		if ( bag.Key != null ) UixStore.DeleteChest( bag.Key );
	}

	/// <summary>Objets rangés par ce joueur et restés dans des sacs au sol.</summary>
	public List<UixStack> StoredBy( long steamId ) =>
		_bags.SelectMany( x => x.Slots ).Where( x => x != null && x.StoredBy == steamId ).ToList();
}
