using System.Collections.Generic;

sealed class ObjectMetadata
{
    internal JsClassFunction ClassOwner;
    internal ulong ClassFieldStates;
    internal TsObject ParentPrototype;
    internal Dictionary<string, JsDescriptorObject.Descriptor> Descriptors;
    internal bool HasInstanceProperties => ParentPrototype != null || Descriptors != null || ClassFieldStates != 0;
    internal ObjectMetadata Copy() => new() {ClassOwner = ClassOwner, ClassFieldStates = ClassFieldStates, ParentPrototype = ParentPrototype, Descriptors = Descriptors};
}

public abstract partial class TsObject
{
    // A field-loop cache starts with this marker rather than null. It cannot
    // equal propertyState (which holds only ObjectPropertyState instances), so
    // the loop can compare headers without another cache-null test per item.
    static readonly object emptyClassFieldLayout = new();
    public static object EmptyClassFieldLayoutToken() => emptyClassFieldLayout;
    protected object ClassFieldLayoutToken() =>
        propertyState is SharedClassPropertyState ? propertyState : emptyClassFieldLayout;

    // Shared class headers are immutable. This token changes when fields become
    // absent/undefined or an instance acquires descriptors or a custom prototype.
    protected object ClassLayoutToken() => propertyState is SharedClassPropertyState ? propertyState : null;
    // The caller obtained a non-null token after validating its field mask.
    protected bool MatchesClassLayout(object token) => ReferenceEquals(propertyState, token);
    // Empty class headers are shared and immutable. Copy before storing
    // metadata belonging to a particular instance.
    ObjectPropertyState WritablePropertyState()
    {
        if (propertyState is SharedClassPropertyState) propertyState = new ObjectPropertyState {Metadata = propertyState.Metadata.Copy()};
        return propertyState ??= new ObjectPropertyState();
    }
    ObjectMetadata EnsureMetadata() => WritablePropertyState().Metadata ??= new ObjectMetadata();
    protected ulong ClassFieldStates
    {
        get => propertyState is SharedClassPropertyState shared ? shared.States : propertyState?.Metadata?.ClassFieldStates ?? 0;
        set {
            if (ClassFieldStates == value) return;
            if (propertyState is SharedClassPropertyState shared && shared.Metadata.ClassOwner is JsClassFunction owner)
                propertyState = owner.NumericInstanceState(value);
            else EnsureMetadata().ClassFieldStates = value;
        }
    }
    // Called only for fresh instances, before any source code can observe them.
    protected void InitializeFreshClassState(JsClassFunction owner, ulong states) =>
        propertyState = owner != null ? owner.NumericInstanceState(states) : new SharedClassPropertyState(null, states);
    internal void InitializeFreshClassState(ObjectPropertyState header) => propertyState = header;

    internal JsClassFunction ClassOwner
    {
        get => propertyState?.Metadata?.ClassOwner;
        set {
            if (propertyState == null || propertyState is SharedClassPropertyState) {
                ulong states = ClassFieldStates;
                propertyState = value != null ? value.NumericInstanceState(states) : states == 0 ? null :
                    new ObjectPropertyState {Metadata = new ObjectMetadata {ClassFieldStates = states}};
            }
            else if (value != null || propertyState.Metadata != null) EnsureMetadata().ClassOwner = value;
        }
    }
    internal TsObject ClassParentPrototype
    {
        get => propertyState?.Metadata?.ParentPrototype;
        set { if (value != null || propertyState?.Metadata != null) EnsureMetadata().ParentPrototype = value; }
    }
    internal Dictionary<string, JsDescriptorObject.Descriptor> PropertyDescriptors
    {
        get => propertyState?.Metadata?.Descriptors;
        set { if (value != null || propertyState?.Metadata != null) EnsureMetadata().Descriptors = value; }
    }
}

sealed class SharedClassPropertyState : ObjectPropertyState
{
    internal readonly ulong States;
    internal SharedClassPropertyState(JsClassFunction owner, ulong states = 0) {States = states; Metadata = new ObjectMetadata {ClassOwner = owner, ClassFieldStates = states};}
}
