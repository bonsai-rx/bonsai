using System.ComponentModel;

namespace Bonsai.Core.Tests
{
    [Category("PropertyType")]
    [Description("The description declared by the property type.")]
    [Editor("Bonsai.Core.Tests.PropertyTypeEditor, Bonsai.Core.Tests", DesignTypes.UITypeEditor)]
    [TypeConverter(typeof(ExpandableObjectConverter))]
    public class AnnotatedType
    {
    }
}
