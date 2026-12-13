using System.Collections.Generic;
using System.Reflection;

namespace Bonsai.Editor
{
    internal interface IScriptEnvironment
    {
        string ProjectFullPath { get; }

        AssemblyName AssemblyName { get; }

        bool UpToDate { get; }

        bool DebugScripts { get; set; }

        void AddAssemblyReferences(IEnumerable<string> assemblyReferences);
    }
}
