using System;
using System.Linq;
using System.Reflection;
using Editor;
using Sandbox;

namespace UnionInventory.Tools;

/// <summary>
/// Développement seulement. Pour un projet de type addon, s&amp;box compile Code/ mais n'inscrit dans le jeu
/// que le C# du mode de jeu parent : l'inventaire restait absent jusqu'au premier rechargement à chaud.
/// Ce fichier fait cette inscription dès que l'éditeur a chargé le jeu.
/// Il passe par des membres internes du moteur : si une mise à jour les change, il le signale et ne fait rien d'autre.
/// Il n'a aucun effet sur un serveur, où un addon publié ne livre pas son C#.
/// </summary>
internal static class UnionAddonCodeLoader
{
	const BindingFlags Any = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	static object _done;
	static bool _failed;

	[EditorEvent.Frame]
	public static void Frame() => Enroll();

	// Dernière chance avant la création de la scène de jeu.
	[Event( "scene.startplay" )]
	public static void StartPlay() => Enroll();

	static void Enroll()
	{
		if ( _failed || Project.Current?.Config?.Type != "addon" ) return;
		try
		{
			var dll = AppDomain.CurrentDomain.GetAssemblies().First( x => x.GetName().Name == "Sandbox.GameInstance" )
				.GetType( "Sandbox.GameInstanceDll", true );
			var current = dll.GetProperty( "Current", Any )?.GetValue( null ) ?? dll.GetField( "Current", Any )?.GetValue( null );
			// Le registre du jeu est recréé à chaque chargement : on le refait alors aussi.
			if ( current == null ) return;
			var enroller = dll.GetProperty( "AssemblyEnroller", Any ).GetValue( current );
			if ( enroller == null || ReferenceEquals( enroller, _done ) ) return;

			var assemblies = (Array)enroller.GetType().GetMethod( "GetLoadedAssemblies", Any ).Invoke( enroller, null );
			// Vide : le mode de jeu n'est pas encore inscrit, et l'addon en dépend.
			if ( assemblies.Length == 0 ) return;

			var ident = Project.Current.Config.FullIdent;
			enroller.GetType().GetMethod( "LoadPackage", Any ).Invoke( enroller, new object[] { ident, true } );
			_done = enroller;

			// Les fiches .item ont été ignorées tant que leur type était inconnu du jeu.
			typeof( GameResource ).Assembly.GetType( "Sandbox.ResourceLoader", true )
				.GetMethods( Any ).First( x => x.Name == "LoadAllGameResource" )
				.Invoke( null, new object[] { Sandbox.FileSystem.Mounted, false, null } );
			Log.Info( $"[Union] C# de {ident} chargé dans le jeu." );
		}
		catch ( Exception e )
		{
			_failed = true;
			Log.Warning( $"[Union] C# de l'addon non chargé, s&box a peut-être changé : {(e.InnerException ?? e).Message}" );
		}
	}
}
