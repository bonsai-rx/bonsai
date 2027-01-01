using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;

namespace Bonsai.Core.Tests
{
    static class EmbeddedResources
    {
        static readonly string Prefix = typeof(EmbeddedResources).Namespace + ".";

        public static Stream Open(string name)
        {
            return typeof(EmbeddedResources).Assembly.GetManifestResourceStream(Prefix + name);
        }

        public static WorkflowBuilder LoadWorkflow(string name)
        {
            using var stream = Open(name);
            using var reader = XmlReader.Create(stream);
            return WorkflowBuilder.Load(reader);
        }

        public static IEnumerable<string> GetWorkflowNames()
        {
            return typeof(EmbeddedResources).Assembly
                .GetManifestResourceNames()
                .Where(name => name.StartsWith(Prefix) && name.EndsWith(".bonsai"))
                .Select(name => name.Substring(Prefix.Length));
        }
    }
}
