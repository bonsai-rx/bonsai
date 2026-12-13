using System.Xml;
using System.Xml.Serialization;

namespace Bonsai.Editor.Layout
{
    /// <summary>
    /// Represents the layout of the visualizer windows of a workflow, as stored in its layout file.
    /// </summary>
    public class VisualizerLayout
    {
        /// <summary>
        /// Gets or sets the version of the editor that saved the layout.
        /// </summary>
        [XmlAttribute]
        public string Version { get; set; }

        /// <summary>
        /// Gets the collection of visualizer window settings for the nodes of the workflow.
        /// </summary>
        [XmlElement(nameof(WindowSettings))]
        public VisualizerWindowSettingsCollection WindowSettings { get; } = new VisualizerWindowSettingsCollection();

        /// <summary>
        /// Gets or sets the collection of visualizer window settings stored in the legacy layout format.
        /// </summary>
        // [Obsolete]
        [XmlElement(nameof(DialogSettings))]
        public VisualizerWindowSettingsCollection DialogSettings { get; set; }

        /// <summary>
        /// Loads a visualizer layout from the specified file.
        /// </summary>
        /// <param name="uri">The path or URI of the layout file.</param>
        /// <returns>
        /// The loaded visualizer layout, with any settings stored in the legacy layout format moved to
        /// <see cref="WindowSettings"/>.
        /// </returns>
        public static VisualizerLayout Load(string uri)
        {
            using var reader = XmlReader.Create(uri);
            var layout = (VisualizerLayout)Serializer.Deserialize(reader);
            UpgradeLegacyLayout(layout);
            return layout;
        }

        private static void UpgradeLegacyLayout(VisualizerLayout layout)
        {
            if (layout?.DialogSettings is not null)
            {
                foreach (var legacySettings in layout.DialogSettings)
                {
                    UpgradeLegacyLayout(legacySettings.NestedLayout);
#pragma warning disable CS0612 // Type or member is obsolete
                    if (legacySettings is WorkflowEditorSettings editorSettings)
                    {
                        UpgradeLegacyLayout(editorSettings.EditorVisualizerLayout);
                    }
#pragma warning restore CS0612 // Type or member is obsolete

                    layout.WindowSettings.Add(legacySettings);
                }
                layout.DialogSettings = null;
            }
        }

        internal static XmlSerializer Serializer
        {
            get { return SerializerFactory.instance; }
        }

        #region SerializerFactory

        static class SerializerFactory
        {
            internal static readonly XmlSerializer instance = new XmlSerializer(typeof(VisualizerLayout));
        }

        #endregion
    }
}
