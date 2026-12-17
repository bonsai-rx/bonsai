using System;
using System.Xml.Serialization;

namespace Bonsai.Expressions
{
    /// <summary>
    /// This type is obsolete. Please use the <see cref="SelectMember"/> operator instead.
    /// </summary>
    [Obsolete]
    [WorkflowElementIcon(nameof(SelectMember))]
    [XmlType("MemberSelector", Namespace = Constants.XmlNamespace)]
    public class MemberSelectorBuilder : SelectMember
    {
    }
}
