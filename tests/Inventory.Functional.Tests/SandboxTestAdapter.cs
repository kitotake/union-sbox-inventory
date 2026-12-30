using System.Text.Json;

namespace Sandbox;

// Adaptateur de test sur disque. Le jeu utilise son propre système de fichiers.
public static class FileSystem
{
	public static TestFileSystem Data { get; set; }
}

public sealed class TestFileSystem( string root )
{
	string Resolve( string path ) => Path.Combine( root, path.Replace( '/', Path.DirectorySeparatorChar ) );
	public bool FileExists( string path ) => File.Exists( Resolve( path ) );
	public void CreateDirectory( string path ) => Directory.CreateDirectory( Resolve( path ) );
	public void DeleteFile( string path ) => File.Delete( Resolve( path ) );
	public string ReadAllText( string path ) => File.ReadAllText( Resolve( path ) );
	public void WriteAllText( string path, string value ) => File.WriteAllText( Resolve( path ), value );
}

public static class Json
{
	public static string Serialize<T>( T value ) => JsonSerializer.Serialize( value );
	public static T Deserialize<T>( string value ) => JsonSerializer.Deserialize<T>( value );
}

public static class Log
{
	public static void Error( string message ) => Console.Error.WriteLine( message );
}
