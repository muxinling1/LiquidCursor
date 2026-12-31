using System;
using System.Runtime.InteropServices;
using Windows.Graphics.Effects;
using Windows.UI.Composition;

// ABI order from Windows.Graphics.Effects.Interop.h. No external Win2D runtime.
[ComVisible(true), Guid("2FC57384-A068-44D7-A331-30982FCF7177")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IGraphicsEffectD2D1Interop {
    void GetEffectId(out Guid id);
    void GetNamedPropertyMapping([MarshalAs(UnmanagedType.LPWStr)] string name,out uint index,out uint mapping);
    void GetPropertyCount(out uint count);
    void GetProperty(uint index,out IntPtr value);
    void GetSource(uint index,out IntPtr source);
    void GetSourceCount(out uint count);
}
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class ProbeEffect : IGraphicsEffect, IGraphicsEffectSource, IGraphicsEffectD2D1Interop {
    readonly IGraphicsEffectSource input;
    readonly bool translate;
    readonly float offset=Shift;
    readonly bool nearest;
    public const int Shift=13;
    public ProbeEffect(IGraphicsEffectSource source) { input=source; Name=""; }
    public ProbeEffect(IGraphicsEffectSource table,float dx) {
        input=table; translate=true; nearest=true; offset=dx; Name="";
    }
    public ProbeEffect(bool translate) {
        input=new CompositionEffectSourceParameter("Background");
        this.translate=translate;
        Name=translate?"Translate":"Invert";
    }
    public string Name {get;set;}
    public void GetEffectId(out Guid id) {
        id=new Guid(translate?"6AA97485-6354-4CFC-908C-E4A74F62C96C":"E0C3784D-CB39-4E84-B6FD-6B72F0810263");
    }
    public void GetNamedPropertyMapping(string name,out uint index,out uint mapping) {
        index=0; mapping=0;
        if(!translate || name!="TransformMatrix") throw new ArgumentException(name);
        index=2; mapping=1;
    }
    public void GetPropertyCount(out uint count) {count=translate?4u:0u;}
    public void GetProperty(uint index,out IntPtr value) {
        if(!translate) throw new ArgumentException();
        // D2D1_2DAFFINETRANSFORM_PROP: interpolation, soft borders, matrix, sharpness.
        var props=(IPropertyFactory)System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeMarshal.GetActivationFactory(typeof(Windows.Foundation.PropertyValue));
        switch(index) {
            case 0: value=props.UInt32(nearest?0u:1u); break;
            case 1: value=props.UInt32(0); break;
            case 2: value=props.Singles(6,new float[]{1,0,0,1,offset,0}); break;
            case 3: value=props.Single(0); break;
            default: throw new ArgumentOutOfRangeException();
        }
    }
    public void GetSource(uint index,out IntPtr source) {
        if(index!=0) throw new ArgumentOutOfRangeException();
        source=Marshal.GetComInterfaceForObject(input,typeof(IGraphicsEffectSource));
    }
    public void GetSourceCount(out uint count) {count=1;}
}

// IPropertyValueStatics order from Windows.Foundation.idl. Return the actual
// IPropertyValue pointer instead of letting .NET unbox numeric properties.
[ComImport, Guid("629BDBC8-D932-4FF4-96B9-8D96C5C1E858")]
[InterfaceType(ComInterfaceType.InterfaceIsIInspectable)]
interface IPropertyFactory {
    void Empty(); void U8(); void I16(); void U16(); void I32();
    IntPtr UInt32(uint value);
    void I64(); void U64();
    IntPtr Single(float value);
    void F64(); void Char16(); IntPtr Boolean(byte value); void String(); void Inspectable();
    void Guid(); void DateTime(); void TimeSpan(); void Point(); void Size(); void Rect();
    void U8s(); void I16s(); void U16s(); void I32s(); void U32s(); void I64s(); void U64s();
    IntPtr Singles(uint size,[In, MarshalAs(UnmanagedType.LPArray,SizeParamIndex=0)] float[] values);
}
