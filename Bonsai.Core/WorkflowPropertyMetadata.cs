using System;
using System.Reflection;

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
            bool isReadOnly,
            CustomAttributeData[] attributes)
        {
            Name = name;
            PropertyType = propertyType;
            Description = description;
            IsReadOnly = isReadOnly;
            Attributes = attributes;
        }

        internal CustomAttributeData[] Attributes { get; }

        /// <summary>
        /// Gets the name of the externalized property.
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// Gets the type of the externalized property, or <see langword="null"/> if the property is
        /// declared only by a type descriptor that cannot be evaluated without loading the workflow.
        /// </summary>
        public Type PropertyType { get; }

        /// <summary>
        /// Gets the description of the externalized property.
        /// </summary>
        public string Description { get; }

        /// <summary>
        /// Gets a value indicating whether the externalized property is read-only.
        /// </summary>
        public bool IsReadOnly { get; }

        /// <summary>
        /// Gets the attributes declared on the properties targeted by the externalized property.
        /// </summary>
        /// <returns>
        /// An array of <see cref="CustomAttributeData"/> objects with the attributes that every target
        /// property declares or inherits with the same arguments.
        /// </returns>
        public CustomAttributeData[] GetAttributes()
        {
            return (CustomAttributeData[])Attributes.Clone();
        }
    }
}
