using System;
using System.Reflection;

namespace Bonsai.Design
{
    static class TypeVisitor
    {
        internal static void VisitMember(this Type type, Action<MemberInfo, Type> visitor)
        {
            foreach (var member in ExpressionHelper.GetSelectableMembers(type))
            {
                var memberType = member is PropertyInfo property ? property.PropertyType : ((FieldInfo)member).FieldType;
                visitor(member, memberType);
            }
        }
    }
}
