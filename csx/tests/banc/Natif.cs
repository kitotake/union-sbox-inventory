using System.Reflection; using System.Runtime.InteropServices;
// Le moteur natif (C++ : rendu, physique, son) est absent. Chaque fonction native manquante est remplacée par une
// fonction qui ne fait rien et renvoie 0 : le code C# de s&box (scène, composants, réseau, panneaux) tourne, sans rendu ni physique.
static unsafe class Natif {
 [UnmanagedCallersOnly] static nint Rien() => 0;
 [UnmanagedCallersOnly] static int Borne(int n) => K4os.Compression.LZ4.LZ4Codec.MaximumOutputSize(n);
 [UnmanagedCallersOnly] static int Compresser(nint s, nint d, int n, int max) => K4os.Compression.LZ4.LZ4Codec.Encode((byte*)s,n,(byte*)d,max);
 [UnmanagedCallersOnly] static int Decompresser(nint s, nint d, int n, int max) => K4os.Compression.LZ4.LZ4Codec.Decode((byte*)s,n,(byte*)d,max);
 public static int Brancher(){ var lz4=new Dictionary<string,nint>{ ["LZ4Glue_CompressBound"]=(nint)(delegate* unmanaged<int,int>)&Borne, ["LZ4Glue_Compress"]=(nint)(delegate* unmanaged<nint,nint,int,int,int>)&Compresser, ["LZ4Glue_Decompress"]=(nint)(delegate* unmanaged<nint,nint,int,int,int>)&Decompresser }; nint stub=(nint)(delegate* unmanaged<nint>)&Rien; int n=0;
  foreach(var a in AppDomain.CurrentDomain.GetAssemblies().Where(a=>a.GetName().Name.StartsWith("Sandbox.")).ToArray())
   foreach(var t in a.GetTypes()) if(!t.ContainsGenericParameters) foreach(var f in t.GetFields(BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly))
    if(f.FieldType.IsUnmanagedFunctionPointer&&!f.IsInitOnly){ if((nint)f.GetValue(null)==0){ f.SetValue(null,lz4.TryGetValue(f.Name,out var vrai)?vrai:stub); n++; } }
  return n; } }
