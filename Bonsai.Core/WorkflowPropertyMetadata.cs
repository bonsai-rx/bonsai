using System;
using System.ComponentModel;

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
            bool isReadOnly,
            AttributeCollection attributes,
            string description = null,
            string category = null)
        {
            Name = name;
            PropertyType = propertyType;
            Attributes = attributes;
            Description = description ?? ((DescriptionAttribute)attributes[typeof(DescriptionAttribute)]).Description;
            Category = category ?? ((CategoryAttribute)attributes[typeof(CategoryAttribute)]).Category;
            IsReadOnly = isReadOnly || ((ReadOnlyAttribute)attributes[typeof(ReadOnlyAttribute)]).IsReadOnly;

            var converter = (TypeConverterAttribute)attributes[typeof(TypeConverterAttribute)];
            ConverterTypeName = string.IsNullOrEmpty(converter?.ConverterTypeName) ? null : converter.ConverterTypeName;
        }

        internal AttributeCollection Attributes { get; }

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
        /// Gets the name of the category used to group the externalized property.
        /// </summary>
        public string Category { get; }

        /// <summary>
        /// Gets a value indicating whether the externalized property is read-only.
        /// </summary>
        public bool IsReadOnly { get; }

        /// <summary>
        /// Gets the assembly qualified name of the type converter declared for the externalized
        /// property, if any.
        /// </summary>
        public string ConverterTypeName { get; }

        /// <summary>
        /// Gets the assembly qualified name of the editor declared for the externalized property
        /// with the specified base type.
        /// </summary>
        /// <param name="editorBaseTypeName">The assembly qualified name of the base type of the editor.</param>
        /// <returns>
        /// The assembly qualified name of the editor, as declared, or <see langword="null"/> if no
        /// editor with the specified base type is declared.
        /// </returns>
        /// <exception cref="ArgumentNullException">
        /// <paramref name="editorBaseTypeName"/> is <see langword="null"/>.
        /// </exception>
        public string GetEditorTypeName(string editorBaseTypeName)
        {
            if (editorBaseTypeName == null)
                throw new ArgumentNullException(nameof(editorBaseTypeName));

            var baseTypeName = GetFullTypeName(editorBaseTypeName);
            if (Attributes[typeof(EditorAttribute)] is EditorAttribute editor && IsEditorBaseType(editor, baseTypeName))
                return editor.EditorTypeName;

            foreach (Attribute attribute in Attributes)
            {
                if (attribute is EditorAttribute other && IsEditorBaseType(other, baseTypeName))
                    return other.EditorTypeName;
            }

            return null;
        }

        static bool IsEditorBaseType(EditorAttribute editor, string baseTypeName)
        {
            return !string.IsNullOrEmpty(editor.EditorBaseTypeName) && GetFullTypeName(editor.EditorBaseTypeName) == baseTypeName;
        }

        static string GetFullTypeName(string typeName)
        {
            return typeName.Split(',')[0].Trim();
        }
    }
}
