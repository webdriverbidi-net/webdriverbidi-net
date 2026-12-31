// Prints the assembly version and the file version an assembly is stamped with, separated by a space,
// read without loading it. Run as a .NET file-based program:
//
//   dotnet run scripts/print-assembly-version.cs -- <assembly-path>
//
// Exit codes:
//   0 — the versions were printed
//   2 — usage error

using System.Diagnostics;
using System.Reflection;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: print-assembly-version.cs <assembly-path>");
    return 2;
}

Console.WriteLine($"{AssemblyName.GetAssemblyName(args[0]).Version} {FileVersionInfo.GetVersionInfo(args[0]).FileVersion}");
return 0;
