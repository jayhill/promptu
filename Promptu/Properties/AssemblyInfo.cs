using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

// General Information about an assembly is controlled through the following 
// set of attributes. Change these attribute values to modify the information
// associated with an assembly.
[assembly: AssemblyDescription("")]
[assembly: AssemblyCompany("")]
[assembly: AssemblyCopyright("Copyright © 2009")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

// Setting ComVisible to false makes the types in this assembly not visible 
// to COM components.  If you need to access a type in this assembly from 
// COM, set the ComVisible attribute to true on that type.
[assembly: ComVisible(false)]

// The following GUID is for the ID of the typelib if this project is exposed to COM
[assembly: Guid("7bbcfef0-052f-4a9c-a5d4-9c0491d1e98c")]

//[assembly: InternalsVisibleTo("Promptu.WinformsUI")]
[assembly: InternalsVisibleTo("Promptu.WpfUI")]
[assembly: InternalsVisibleTo("Promptu.Tests")]
[assembly: InternalsVisibleTo("Promptu.VoiceRecognition")]

#if DEBUG
[assembly: InternalsVisibleTo("PromptuExtrasDecompiler")]
#endif

