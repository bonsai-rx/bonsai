using System;
using System.IO;
using System.Reflection;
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
            WorkflowElement = WorkflowMetadataReader.GetWorkflowElement(document);
            AssemblyResolver = assemblyResolver;
        }

        internal XElement WorkflowElement { get; }

        internal Func<AssemblyName, Assembly> AssemblyResolver { get; }

        /// <summary>
        /// Gets the description of the workflow.
        /// </summary>
        public string Description { get; }

        /// <summary>
        /// Gets the raw XML markup of the workflow.
        /// </summary>
        public virtual string WorkflowMarkup => null;

        /// <summary>
        /// Gets the range of input arguments accepted by the workflow.
        /// </summary>
        public Range<int> ArgumentRange
        {
            get
            {
                argumentRange ??= WorkflowMetadataReader.GetArgumentRange(WorkflowElement);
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
                if (WorkflowElement == null)
                    return Array.Empty<WorkflowPropertyMetadata>();
                properties = WorkflowPropertyResolver.GetProperties(WorkflowElement, AssemblyResolver);
            }

            return (WorkflowPropertyMetadata[])properties.Clone();
        }

        /// <summary>
        /// Gets the names of the assemblies referenced by the workflow and by every workflow it includes.
        /// </summary>
        /// <returns>
        /// An array of <see cref="AssemblyName"/> objects containing the names of the referenced
        /// assemblies.
        /// </returns>
        /// <exception cref="FileNotFoundException">
        /// An assembly containing an included workflow could not be found.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// An included workflow could not be found.
        /// </exception>
        public AssemblyName[] GetReferencedAssemblies()
        {
            return WorkflowMetadataReader.GetReferencedAssemblies(WorkflowElement, AssemblyResolver);
        }

        /// <summary>
        /// Gets the extension types required to deserialize the XML markup.
        /// </summary>
        /// <returns>
        /// An array that contains all the types that are required to deserialize the XML markup.
        /// </returns>
        public virtual Type[] GetExtensionTypes()
        {
            return Type.EmptyTypes;
        }
    }
}
