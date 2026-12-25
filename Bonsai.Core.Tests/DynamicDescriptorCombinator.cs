using System;
using System.ComponentModel;

namespace Bonsai.Core.Tests
{
    [Combinator]
    [Description("Represents an operator with a property declared only by its type description provider.")]
    [TypeDescriptionProvider(typeof(DynamicDescriptorTypeDescriptionProvider))]
    public class DynamicDescriptorCombinator
    {
        int gain;

        [Description("The value used to test properties found by reflection.")]
        public int Value { get; set; }

        public IObservable<TSource> Process<TSource>(IObservable<TSource> source)
        {
            return source;
        }

        class DynamicDescriptorTypeDescriptionProvider : TypeDescriptionProvider
        {
            static readonly TypeDescriptionProvider parentProvider = TypeDescriptor.GetProvider(typeof(DynamicDescriptorCombinator));

            public DynamicDescriptorTypeDescriptionProvider()
                : base(parentProvider)
            {
            }

            public override ICustomTypeDescriptor GetExtendedTypeDescriptor(object instance)
            {
                return new GainTypeDescriptor();
            }
        }

        class GainTypeDescriptor : CustomTypeDescriptor
        {
            public override PropertyDescriptorCollection GetProperties()
            {
                return GetProperties(null);
            }

            public override PropertyDescriptorCollection GetProperties(Attribute[] attributes)
            {
                return new PropertyDescriptorCollection(new PropertyDescriptor[] { new GainPropertyDescriptor() });
            }
        }

        class GainPropertyDescriptor : PropertyDescriptor
        {
            public GainPropertyDescriptor()
                : base("Gain", null)
            {
            }

            public override Type ComponentType => typeof(DynamicDescriptorCombinator);

            public override bool IsReadOnly => false;

            public override Type PropertyType => typeof(int);

            public override bool CanResetValue(object component) => false;

            public override object GetValue(object component) => ((DynamicDescriptorCombinator)component).gain;

            public override void ResetValue(object component)
            {
            }

            public override void SetValue(object component, object value)
            {
                ((DynamicDescriptorCombinator)component).gain = (int)value;
            }

            public override bool ShouldSerializeValue(object component) => false;
        }
    }
}
