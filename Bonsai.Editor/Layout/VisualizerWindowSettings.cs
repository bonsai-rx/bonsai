using System.Drawing;
using System.Xml.Serialization;
using System.Collections.ObjectModel;
using System.Xml.Linq;
using System.Windows.Forms;

namespace Bonsai.Editor.Layout
{
    /// <summary>
    /// Represents the settings of the visualizer window for a single workflow node.
    /// </summary>
#pragma warning disable CS0612 // Type or member is obsolete
    [XmlInclude(typeof(WorkflowEditorSettings))]
#pragma warning restore CS0612 // Type or member is obsolete
    public class VisualizerWindowSettings
    {
        [XmlIgnore]
        internal int? Index { get; set; }

        /// <summary>
        /// Gets or sets the position of the node in its workflow, as text.
        /// </summary>
        [XmlAttribute(nameof(Index))]
        public string IndexXml
        {
            get => Index.HasValue ? Index.GetValueOrDefault().ToString() : null;
            set => Index = !string.IsNullOrEmpty(value) ? int.Parse(value) : null;
        }

        [XmlIgnore]
        internal object Tag { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the visualizer window is visible.
        /// </summary>
        public bool Visible { get; set; } = true;

        /// <summary>
        /// Gets or sets the screen location of the visualizer window.
        /// </summary>
        public Point Location { get; set; }

        /// <summary>
        /// Gets or sets the size of the visualizer window.
        /// </summary>
        public Size Size { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether the visualizer window is minimized, maximized,
        /// or normal.
        /// </summary>
        public FormWindowState WindowState { get; set; }

        [XmlIgnore]
        internal Rectangle Bounds
        {
            get { return new Rectangle(Location, Size); }
            set
            {
                Location = value.Location;
                Size = value.Size;
            }
        }

        /// <summary>
        /// Gets or sets the full name of the visualizer type.
        /// </summary>
        public string VisualizerTypeName { get; set; }

        /// <summary>
        /// Gets or sets the settings stored by the visualizer itself.
        /// </summary>
        public XElement VisualizerSettings { get; set; }

        /// <summary>
        /// Gets or sets the layout of the visualizer windows inside a nested workflow.
        /// </summary>
        public VisualizerLayout NestedLayout { get; set; }

        /// <summary>
        /// Gets the collection of mashup source positions stored in the legacy layout format.
        /// </summary>
        // [Obsolete]
        public Collection<int> Mashups { get; } = new Collection<int>();

        /// <summary>
        /// Gets a value indicating whether the <see cref="Visible"/> property should be serialized.
        /// </summary>
        public bool VisibleSpecified => !Visible;

        /// <summary>
        /// Gets a value indicating whether the <see cref="Location"/> property should be serialized.
        /// </summary>
        public bool LocationSpecified => !Location.IsEmpty;

        /// <summary>
        /// Gets a value indicating whether the <see cref="Size"/> property should be serialized.
        /// </summary>
        public bool SizeSpecified => !Size.IsEmpty;

        /// <summary>
        /// Gets a value indicating whether the <see cref="WindowState"/> property should be
        /// serialized.
        /// </summary>
        public bool WindowStateSpecified => WindowState != FormWindowState.Normal;

        /// <summary>
        /// Gets a value indicating whether the <see cref="NestedLayout"/> property should be
        /// serialized.
        /// </summary>
        public bool NestedLayoutSpecified => NestedLayout?.WindowSettings.Count > 0;

        /// <summary>
        /// Gets a value indicating whether the <see cref="Mashups"/> property should be serialized.
        /// </summary>
        public bool MashupsSpecified => false;
    }
}
