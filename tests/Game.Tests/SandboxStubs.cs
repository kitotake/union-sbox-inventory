// Substituts minimaux du moteur. Ils reproduisent les signatures utilisées, pas le comportement de s&box.
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Sandbox;

public interface IValid { bool IsValid { get; } }
public static class ValidExtensions { public static bool IsValid( this IValid x ) => x != null && x.IsValid; }

public sealed class PropertyAttribute : Attribute { }
public sealed class TitleAttribute( string title ) : Attribute { public string Title => title; }
public sealed class AssetTypeAttribute : Attribute { public string Name, Extension, Category; }
public enum SyncFlags { FromHost }
public sealed class SyncAttribute( SyncFlags flags ) : Attribute { public SyncFlags Flags => flags; }
public static class Rpc
{
	public sealed class HostAttribute : Attribute { }
	public sealed class OwnerAttribute : Attribute { }
	public static Connection Caller { get; set; }
}
public static class Networking { public static bool IsHost = true; public static bool IsActive = false; }
public struct SteamId { public long Value; public static implicit operator long( SteamId id ) => id.Value; }
public sealed class Connection { public SteamId SteamId; public bool IsHost; }
public static class RealTime { public static float Now; }

public record struct Vector3( float x, float y, float z )
{
	public static Vector3 Up => new( 0, 0, 1 );
	public static Vector3 operator +( Vector3 a, Vector3 b ) => new( a.x + b.x, a.y + b.y, a.z + b.z );
	public static Vector3 operator -( Vector3 a, Vector3 b ) => new( a.x - b.x, a.y - b.y, a.z - b.z );
	public static Vector3 operator *( Vector3 a, float f ) => new( a.x * f, a.y * f, a.z * f );
	public static float DistanceBetween( Vector3 a, Vector3 b ) { var d = a - b; return MathF.Sqrt( d.x * d.x + d.y * d.y + d.z * d.z ); }
}
public struct Rotation { public Vector3 Forward => new( 1, 0, 0 ); public static Rotation Identity => default; public static Rotation From( Angles a ) => default; }
public struct Ray { public Vector3 Position, Forward; }
public struct Angles { }
public struct Transform( Vector3 position ) { public Vector3 Position => position; }

public sealed class GameObject : IValid
{
	public static List<GameObject> Created = new();
	public List<Component> All = new();
	public ComponentList Components => new( this );
	public GameObject() : this( true, "" ) { }
	public GameObject( bool enabled, string name ) { Enabled = enabled; Name = name; Created.Add( this ); }
	public GameObject( GameObject parent, bool enabled, string name ) : this( enabled, name ) => Parent = parent;
	public string Name;
	public bool Enabled;
	public bool IsDestroyed { get; private set; }
	public bool IsValid => !IsDestroyed;
	public GameObject Parent;
	public Vector3 WorldPosition;
	public Vector3 LocalPosition;
	public Rotation LocalRotation;
	public bool IsPrefabInstanceRoot => PrefabInstanceSource != null;
	public string PrefabInstanceSource;
	public void Destroy() => IsDestroyed = true;
	public void NetworkSpawn() { }
	public Func<bool> FailSpawn;
	public void NetworkSpawn( Connection owner ) { if ( FailSpawn?.Invoke() == true ) throw new InvalidOperationException( "panne" ); Spawned = true; }
	public bool Spawned;
	public JsonObject Serialize() => new() { ["source"] = PrefabInstanceSource };
	public void Deserialize( JsonObject json ) => Add( new BaseInventoryItem() );
	public T Add<T>( T component ) where T : Component { component.GameObject = this; All.Add( component ); return component; }
	public T GetComponent<T>( bool includeDisabled = false ) => All.OfType<T>().FirstOrDefault();
	public GameObject Clone( Transform t, GameObject parent = null, bool startEnabled = true ) => new( startEnabled, Name ) { WorldPosition = t.Position };
	public static Func<string, GameObject> Prefabs = _ => null;
	public static GameObject GetPrefab( string path ) => Prefabs( path );
}

public sealed class ComponentList( GameObject go )
{
	public T Create<T>() where T : Component, new() => go.Add( new T() );
	public T GetInAncestorsOrSelf<T>() => go.GetComponent<T>();
	public T GetInDescendantsOrSelf<T>() => go.GetComponent<T>();
	public T Get<T>( FindMode mode = default ) => go.GetComponent<T>();
	public IEnumerable<T> GetAll<T>( FindMode mode = default ) => go.All.OfType<T>();
}

public struct TraceResult { public bool Hit, StartedSolid; public Vector3 EndPosition, Normal; public GameObject GameObject; }
public sealed class TraceBuilder
{
	public static GameObject Obstacle;
	Vector3 _end;
	public TraceBuilder Ray( Vector3 a, Vector3 b ) { _end = b; return this; }
	public TraceBuilder Radius( float r ) => this;
	public TraceBuilder IgnoreGameObjectHierarchy( GameObject go ) => this;
	// Le rayon descendant du dépôt touche le sol ; le reste ne touche que l'obstacle de test.
	public TraceResult Run() => new() { Hit = Obstacle != null || _end.z < -50, GameObject = Obstacle, EndPosition = _end, Normal = Vector3.Up };
}
public sealed class Scene
{
	public static Scene Current = new();
	public TraceBuilder Trace => new();
	public IEnumerable<T> GetAllComponents<T>() => GameObject.Created.Where( x => !x.IsDestroyed ).SelectMany( x => x.All ).OfType<T>();
	public IDisposable Push() => new Nothing();
	sealed class Nothing : IDisposable { public void Dispose() { } }
}

public class Component : IValid
{
	public interface IPressable
	{
		public struct Event { public Component Source; }
		bool Press( Event e );
	}
	public sealed class NetworkInfo { public Connection Owner; }
	public GameObject GameObject;
	public Scene Scene => Scene.Current;
	public NetworkInfo Network { get; } = new();
	public ComponentList Components => new( GameObject );
	public T GetComponent<T>( bool includeDisabled = false ) => GameObject.GetComponent<T>();
	public Vector3 WorldPosition { get => GameObject.WorldPosition; set => GameObject.WorldPosition = value; }
	public Rotation WorldRotation => default;
	public bool IsValid => GameObject is { IsDestroyed: false };
	public bool IsProxy => false;
	protected virtual void OnAwake() { }
	protected virtual void OnValidate() { }
	protected virtual void OnStart() { }
	protected virtual void OnUpdate() { }
	protected virtual void OnFixedUpdate() { }
	protected virtual void OnDisabled() { }
	protected virtual void OnDestroy() { }
	public void TestStart() => OnStart();
}

public class ModelRenderer : Component { public Model Model; }
public sealed class SkinnedModelRenderer : ModelRenderer
{
	public SkinnedModelRenderer BoneMergeTarget;
	public bool CreateBoneObjects;
	public GameObject GetBoneObject( string name ) => null;
}
public sealed class BoxCollider : Component { }
public sealed class Rigidbody : Component { }
public sealed class Model { public static Model Load( string path ) => new(); }
public sealed class Texture { public string ResourcePath; }
public static class Input
{
	public static HashSet<string> Held = new(), Cleared = new(), Tapped = new();
	public static class Keyboard { public static bool Pressed( string key ) => Tapped.Contains( key ); public static bool Down( string key ) => Held.Contains( key ); }
	public static void Clear( string action ) => Cleared.Add( action );
}

public class GameResource { }
public sealed class PrefabFile : GameResource { public string ResourcePath; }
public static class ResourceLibrary
{
	public static List<object> Resources = new();
	public static IEnumerable<T> GetAll<T>() => Resources.OfType<T>();
}
public static class SceneUtility { public static void MakeIdGuidsUnique( JsonObject json ) { } }

public enum PickupBehaviour { None, Use }
public class BaseInventoryItem : Component
{
	public BaseInventoryComponent Inventory => null;
	public bool CanBeDropped = true;
	public string DisplayName = "Natif";
	public Texture DisplayIcon;
	public bool CanPickup( BaseInventoryComponent inventory ) => true;
}
public sealed class BaseAmmoPickup : BaseInventoryItem { }
public class BaseInventoryComponent : Component
{
	public PickupBehaviour PickupMode;
	public virtual void PickupWorldItem( BaseInventoryItem item ) { }
	protected virtual bool CanPickupWorldItem( BaseInventoryItem item ) => item.IsValid();
}

public enum FindMode { Default, EverythingInSelfAndDescendants }
public enum ConVarFlags { None, Server }
public sealed class ConCmdAttribute( string name, ConVarFlags flags = ConVarFlags.None ) : Attribute { public string Name => name; public ConVarFlags Flags => flags; }
public static class Game { public static Scene ActiveScene => Scene.Current; }

public static class Log
{
	public static void Info( string m ) { }
	public static void Warning( string m ) { }
	public static void Error( string m ) { }
}
public static class Json
{
	public static string Serialize<T>( T value ) => JsonSerializer.Serialize( value );
	public static T Deserialize<T>( string value ) => JsonSerializer.Deserialize<T>( value );
}

// Disque en mémoire avec injection de pannes.
public static class FileSystem { public static TestFileSystem Data = new(); }
public sealed class TestFileSystem
{
	public Dictionary<string, string> Files = new();
	public Func<string, bool> FailWrite = _ => false;
	public bool FileExists( string path ) => Files.ContainsKey( path );
	public void CreateDirectory( string path ) { }
	public void DeleteFile( string path ) => Files.Remove( path );
	public string ReadAllText( string path ) => Files[path];
	public void WriteAllText( string path, string value )
	{
		if ( FailWrite( path ) ) throw new IOException( "panne simulée" );
		Files[path] = value;
	}
}
