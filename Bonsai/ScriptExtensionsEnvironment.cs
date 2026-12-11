using Bonsai.Configuration;
using Bonsai.Editor;
using System.Collections.Generic;
using System.Reflection;

namespace Bonsai
{
    class ScriptExtensionsEnvironment : IScriptEnvironment
    {
        readonly ScriptExtensions extensions;

        internal ScriptExtensionsEnvironment(ScriptExtensions owner)
        {
            extensions = owner;
        }

        public string ProjectFullPath
        {
            get { return extensions.ProjectFullPath; }
        }

        public AssemblyName AssemblyName
        {
            get { return extensions.AssemblyName; }
        }

        public bool UpToDate
        {
            get { return extensions.UpToDate; }
        }

        public bool DebugScripts
        {
            get { return extensions.DebugScripts; }
            set { extensions.DebugScripts = value; }
        }

        public void AddAssemblyReferences(IEnumerable<string> assemblyReferences)
        {
            extensions.AddAssemblyReferences(assemblyReferences);
        }
    }
}
