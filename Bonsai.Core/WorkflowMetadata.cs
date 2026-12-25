using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;

namespace Bonsai
{
    /// <summary>
    /// Represents metadata retrieved from a serializable XML workflow.
    /// </summary>
    public class WorkflowMetadata
    {
        internal bool Legacy { get; set; }

        internal HashSet<Type> Types { get; set; }

        internal XElement WorkflowElement { get; set; }

        internal Func<AssemblyName, Assembly> AssemblyResolver { get; set; }

        WorkflowPropertyMetadata[] properties;

        /// <summary>
        /// Gets the description of the workflow.
        /// </summary>
        public string Description { get; internal set; }

        /// <summary>
        /// Gets the raw XML markup of the workflow.
        /// </summary>
        public string WorkflowMarkup { get; internal set; }

        /// <summary>
        /// Gets the range of input arguments accepted by the workflow.
        /// </summary>
        public Range<int> ArgumentRange { get; internal set; }

        /// <summary>
        /// Gets the externalized properties of the workflow.
        /// </summary>
        /// <returns>
        /// An array that contains the externalized properties of the workflow, in the order in which
        /// they are declared.
        /// </returns>
        /// <exception cref="FileNotFoundException">
        /// An assembly required to resolve the externalized properties could not be found.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        /// An included workflow could not be found or includes itself, or a type could not be resolved.
        /// </exception>
        /// <exception cref="NotSupportedException">
        /// The workflow is saved in the legacy descriptor format.
        /// </exception>
        public WorkflowPropertyMetadata[] GetProperties()
        {
            if (properties == null)
            {
                if (WorkflowElement == null || AssemblyResolver == null)
                    return Array.Empty<WorkflowPropertyMetadata>();
                properties = WorkflowPropertyResolver.GetProperties(WorkflowElement, AssemblyResolver);
            }

            return (WorkflowPropertyMetadata[])properties.Clone();
        }

        /// <summary>
        /// Gets the extension types required to deserialize the XML markup.
        /// </summary>
        /// <returns>
        /// An array that contains all the types that are required to deserialize the XML markup.
        /// </returns>
        public Type[] GetExtensionTypes()
        {
            System.Reflection.Assembly.GetExecutingAssembly().GetTypes();
            return (Types ?? Enumerable.Empty<Type>()).ToArray();
        }
    }
}
