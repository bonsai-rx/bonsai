using System;

namespace Bonsai
{
    /// <summary>
    /// Represents metadata about a property externalized from a serializable XML workflow.
    /// </summary>
    public sealed class WorkflowPropertyMetadata
    {
        internal WorkflowPropertyMetadata(
            string name,
            Type propertyType,
            string description,
            string category,
            string editorTypeName,
            string converterTypeName)
        {
            Name = name;
            PropertyType = propertyType;
            Description = description;
            Category = category;
            EditorTypeName = editorTypeName;
            ConverterTypeName = converterTypeName;
        }

        /// <summary>
        /// Gets the name of the externalized property.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the type of the externalized property.
        /// </summary>
        /// <remarks>
        /// This value is <see langword="null"/> when the property is declared by a type descriptor
        /// that cannot be evaluated without loading the workflow.
        /// </remarks>
        public Type PropertyType { get; }

        /// <summary>
        /// Gets the description of the externalized property.
        /// </summary>
        public string Description { get; }

        /// <summary>
        /// Gets the name of the category used to group the externalized property.
        /// </summary>
        public string Category { get; }

        /// <summary>
        /// Gets the assembly qualified name of the UI type editor declared for the externalized
        /// property, if any.
        /// </summary>
        public string EditorTypeName { get; }

        /// <summary>
        /// Gets the assembly qualified name of the type converter declared for the externalized
        /// property, if any.
        /// </summary>
        public string ConverterTypeName { get; }
    }
}
