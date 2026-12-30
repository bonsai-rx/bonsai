using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;

namespace Bonsai
{
    /// <summary>
    /// Represents metadata retrieved from a serializable XML workflow.
    /// </summary>
    public class WorkflowMetadata
    {
        Range<int> argumentRange;
        WorkflowPropertyMetadata[] properties;

        internal WorkflowMetadata(XElement document, Func<AssemblyName, Assembly> assemblyResolver)
        {
            Description = WorkflowMetadataReader.GetDescription(document);
            WorkflowXml = WorkflowMetadataReader.GetWorkflowXml(document);
            BaseDirectory = WorkflowMetadataReader.GetBaseDirectory(document);
            AssemblyResolver = assemblyResolver;
        }

        /// <summary>
        /// Reads workflow metadata from the serializable XML workflow representation
        /// at the specified URI.
        /// </summary>
        /// <param name="inputUri">The URI for the file containing the XML data.</param>
        /// <returns>
        /// A <see cref="WorkflowMetadata"/> instance containing the retrieved metadata.
        /// </returns>
        public static WorkflowMetadata Read(string inputUri)
        {
            using var reader = XmlReader.Create(inputUri);
            return Read(reader);
        }

        /// <summary>
        /// Reads workflow metadata from the serializable XML workflow representation.
        /// </summary>
        /// <param name="reader">The <see cref="XmlReader"/> stream from which the metadata is retrieved.</param>
        /// <returns>
        /// A <see cref="WorkflowMetadata"/> instance containing the retrieved metadata.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="reader"/> is <see langword="null"/>.
        /// </exception>
        public static WorkflowMetadata Read(XmlReader reader)
        {
            return Read(reader, WorkflowMetadataReader.ResolveAssembly);
        }

        /// <summary>
        /// Reads workflow metadata from the serializable XML workflow representation, resolving
        /// assembly references with the specified function.
        /// </summary>
        /// <param name="reader">The <see cref="XmlReader"/> stream from which the metadata is retrieved.</param>
        /// <param name="assemblyResolver">
        /// A function that returns the assembly with the specified name, or <see langword="null"/>
        /// if the assembly cannot be found.
        /// </param>
        /// <returns>
        /// A <see cref="WorkflowMetadata"/> instance containing the retrieved metadata.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="reader"/> or <paramref name="assemblyResolver"/> is <see langword="null"/>.
        /// </exception>
        public static WorkflowMetadata Read(XmlReader reader, Func<AssemblyName, Assembly> assemblyResolver)
        {
            return WorkflowMetadataReader.ReadMetadata(reader, assemblyResolver);
        }

        internal XElement WorkflowXml { get; }

        internal string BaseDirectory { get; }

        internal Func<AssemblyName, Assembly> AssemblyResolver { get; }

        /// <summary>
        /// Gets the description of the workflow.
        /// </summary>
        public string Description { get; }

        /// <summary>
        /// Gets the raw XML markup of the workflow.
        /// </summary>
        [EditorBrowsable(EditorBrowsableState.Never)]
        [Obsolete("Use WorkflowBuilder.Load to load a workflow.")]
        public virtual string WorkflowMarkup => null;

        /// <summary>
        /// Gets the range of input arguments accepted by the workflow.
        /// </summary>
        public Range<int> ArgumentRange
        {
            get
            {
                argumentRange ??= WorkflowMetadataReader.GetArgumentRange(WorkflowXml);
                return argumentRange;
            }
        }

        /// <summary>
        /// Gets the externalized properties of the workflow.
        /// </summary>
        /// <returns>
        /// An array that contains the externalized properties of the workflow, in the order in which
        /// they appear when the workflow is loaded.
        /// </returns>
        /// <exception cref="FileNotFoundException">
        /// An assembly required to resolve the externalized properties could not be found.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// An included workflow could not be found or includes itself, a type could not be resolved,
        /// or the workflow has cyclical dependencies.
        /// </exception>
        /// <exception cref="NotSupportedException">
        /// The workflow is saved in the legacy descriptor format.
        /// </exception>
        public WorkflowPropertyMetadata[] GetProperties()
        {
            if (properties == null)
            {
                if (WorkflowXml == null)
                    return Array.Empty<WorkflowPropertyMetadata>();
                var context = new WorkflowMetadataContext(AssemblyResolver, BaseDirectory);
                properties = context.GetWorkflowProperties(WorkflowXml).ToArray();
            }

            return (WorkflowPropertyMetadata[])properties.Clone();
        }

        /// <summary>
        /// Gets the names of the assemblies referenced by the workflow.
        /// </summary>
        /// <returns>
        /// An array of <see cref="AssemblyName"/> objects containing the names of the referenced
        /// assemblies.
        /// </returns>
        public AssemblyName[] GetReferencedAssemblies()
        {
            return WorkflowMetadataReader.GetReferencedAssemblies(WorkflowXml);
        }

        /// <summary>
        /// Gets the extension types required to deserialize the XML markup.
        /// </summary>
        /// <returns>
        /// An array that contains all the types that are required to deserialize the XML markup.
        /// </returns>
        [EditorBrowsable(EditorBrowsableState.Never)]
        [Obsolete("Use GetReferencedAssemblies to list the dependencies of a workflow.")]
        public virtual Type[] GetExtensionTypes()
        {
            return Type.EmptyTypes;
        }
    }
}
