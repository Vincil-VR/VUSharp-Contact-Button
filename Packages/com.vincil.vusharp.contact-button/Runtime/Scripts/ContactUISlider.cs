using UdonSharp;
using UnityEngine;
using VRC.Udon;

namespace Vincil.VUSharp.UI.ContactButton
{
    /// <summary>
    /// Adds contact (touch) input to a Unity UI Slider on a world-space canvas. VR players press the slider by touching
    /// it with a hand or finger, and the value follows their finger along the slider until every contact has left.
    /// Touching anywhere on the slider jumps the value there, the same as clicking a slider's track with a mouse.
    /// Players not in VR, or every player when <see cref="ContactUIElement.UseContact"/> is off, use the regular UI
    /// Slider with the VRChat pointer.
    /// <para>
    /// Reference this type from your own scripts to control the slider and listen for its events. Range, direction,
    /// whole numbers, fill and handle are configured on the UI Slider component itself, exactly as for a regular slider.
    /// </para>
    /// <para>
    /// Expected setup (built by <c>GameObject &gt; Contact Buttons &gt; Contact UI Slider</c>): on this GameObject, a
    /// RectTransform, a UI Slider whose On Value Changed calls this behaviour's <c>_OnUISliderValueChanged</c> event, and a
    /// box-shaped VRCContactReceiver. While contacts are active, the UI Slider is set to non-interactable and its disabled
    /// color shows the normal and pressed tints.
    /// </para>
    /// <para>
    /// Value-changed listeners fire for every change of the value: contact drags, pointer drags, and setting
    /// <see cref="Value"/> from a script (use <see cref="SetValueWithoutNotify(float)"/> to avoid that). Press and release
    /// listeners fire only for contact input; a UI pointer drag doesn't fire them.
    /// </para>
    /// <para>
    /// Everything is local only (no networking). Events fire only on the client of the player who moved the slider,
    /// so sync any shared state yourself (the release event is a good moment to send the final value).
    /// </para>
    /// </summary>
    public abstract class ContactUISlider : ContactUIElement
    {
        [Tooltip("Total depth, in meters, of the touch area centered on the slider's face. A deeper area makes it harder to lose the slider while dragging, but easier to press it by accident.")]
        [SerializeField, Min(0.001f)] protected float contactDepth = 0.03f;

        // Listeners assigned in the inspector. Each receiver is paired with the method name at the same index.
        // These arrays are copied into the runtime listener lists in Start(); edit them through the inspector, not at runtime.
        [SerializeField, HideInInspector] protected UdonBehaviour[] onValueChangedEventReceiversArray;
        [SerializeField, HideInInspector] protected string[] onValueChangedEventReceiverMethodNamesArray;

        [SerializeField, HideInInspector] protected UdonBehaviour[] onPressEventReceiversArray;
        [SerializeField, HideInInspector] protected string[] onPressEventReceiverMethodNamesArray;

        [SerializeField, HideInInspector] protected UdonBehaviour[] onReleaseEventReceiversArray;
        [SerializeField, HideInInspector] protected string[] onReleaseEventReceiverMethodNamesArray;

        /// <summary>
        /// Gets or sets the slider's value, between the UI Slider's Min Value and Max Value (and rounded when Whole Numbers
        /// is on). Setting it fires value-changed listeners if the value actually changes, the same as Unity's
        /// <c>Slider.value</c>.
        /// </summary>
        public float Value
        {
            get => GetSliderValue();
            set => SetSliderValue(value);
        }

        /// <summary>
        /// Gets or sets the value as a 0 to 1 fraction of the slider's range. Setting it fires value-changed listeners
        /// if the value actually changes.
        /// </summary>
        public float NormalizedValue
        {
            get => GetSliderNormalizedValue();
            set => SetSliderNormalizedValue(value);
        }

        /// <summary>
        /// True while a VR player is pressing the slider with contacts, between the press and release events.
        /// </summary>
        public bool IsPressed
        {
            get => GetIsPressed();
        }

        /// <summary>
        /// Sets the slider's value without firing value-changed listeners. Useful when applying a synced value from
        /// another player. While the slider is pressed, the player's finger overrides the value again on the next frame.
        /// </summary>
        public abstract void SetValueWithoutNotify(float value);

        /// <summary>
        /// Registers a method to be called whenever the slider's value changes. Read <see cref="Value"/> inside it to get
        /// the new value.
        /// <para>
        /// The method is called locally with <c>SendCustomEvent</c>, so it must be public and take no parameters.
        /// A listener is identified by its behaviour plus its method name. If that pair is already registered for this event
        /// (including from the inspector), the duplicate is rejected and a warning is logged. Listeners are called in reverse
        /// order of registration, and a listener whose behaviour has been destroyed is removed the next time the event fires.
        /// </para>
        /// <para>
        /// While a player drags the slider this fires up to once per frame, so keep listeners cheap.
        /// </para>
        /// </summary>
        /// <param name="udonSharpBehaviour">The behaviour that receives the event.</param>
        /// <param name="MethodToCallName">Name of the public method to call, ideally given with <c>nameof()</c>.</param>
        public abstract void AddOnValueChangedListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName);
        /// <summary>
        /// Registers a method or custom event on a plain UdonBehaviour (such as an Udon Graph program) to be called whenever
        /// the slider's value changes. See <see cref="AddOnValueChangedListener(UdonSharpBehaviour, string)"/>.
        /// </summary>
        public abstract void AddOnValueChangedListener(UdonBehaviour udonBehaviour, string MethodToCallName);
        /// <summary>
        /// Registers a method to be called when a VR player presses the slider with contacts. Fires before the first value
        /// change of the press. Not fired for UI pointer input.
        /// See <see cref="AddOnValueChangedListener(UdonSharpBehaviour, string)"/> for how listeners are called.
        /// </summary>
        public abstract void AddOnPressListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName);
        /// <summary>
        /// Registers a method or custom event on a plain UdonBehaviour to be called when a VR player presses the slider with contacts.
        /// See <see cref="AddOnPressListener(UdonSharpBehaviour, string)"/>.
        /// </summary>
        public abstract void AddOnPressListener(UdonBehaviour udonBehaviour, string MethodToCallName);
        /// <summary>
        /// Registers a method to be called when a VR player stops pressing the slider (every contact has left). Also fires if
        /// the slider is disabled (GameObject or component) while pressed. Not fired for UI pointer input.
        /// See <see cref="AddOnValueChangedListener(UdonSharpBehaviour, string)"/> for how listeners are called.
        /// </summary>
        public abstract void AddOnReleaseListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName);
        /// <summary>
        /// Registers a method or custom event on a plain UdonBehaviour to be called when a VR player stops pressing the slider.
        /// See <see cref="AddOnReleaseListener(UdonSharpBehaviour, string)"/>.
        /// </summary>
        public abstract void AddOnReleaseListener(UdonBehaviour udonBehaviour, string MethodToCallName);

        /// <summary>
        /// Unregisters a value-changed listener that was added with <see cref="AddOnValueChangedListener(UdonSharpBehaviour, string)"/>
        /// or in the inspector. The behaviour and method name must both match. Safe to call while the event is firing.
        /// </summary>
        /// <returns>True if the listener was found and removed; false if it wasn't registered.</returns>
        public abstract bool RemoveOnValueChangedListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName);
        /// <summary>
        /// Unregisters a value-changed listener on a plain UdonBehaviour. See <see cref="RemoveOnValueChangedListener(UdonSharpBehaviour, string)"/>.
        /// </summary>
        public abstract bool RemoveOnValueChangedListener(UdonBehaviour udonBehaviour, string MethodToCallName);
        /// <summary>
        /// Unregisters a press listener. See <see cref="RemoveOnValueChangedListener(UdonSharpBehaviour, string)"/>.
        /// </summary>
        public abstract bool RemoveOnPressListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName);
        /// <summary>
        /// Unregisters a press listener on a plain UdonBehaviour. See <see cref="RemoveOnValueChangedListener(UdonSharpBehaviour, string)"/>.
        /// </summary>
        public abstract bool RemoveOnPressListener(UdonBehaviour udonBehaviour, string MethodToCallName);
        /// <summary>
        /// Unregisters a release listener. See <see cref="RemoveOnValueChangedListener(UdonSharpBehaviour, string)"/>.
        /// </summary>
        public abstract bool RemoveOnReleaseListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName);
        /// <summary>
        /// Unregisters a release listener on a plain UdonBehaviour. See <see cref="RemoveOnValueChangedListener(UdonSharpBehaviour, string)"/>.
        /// </summary>
        public abstract bool RemoveOnReleaseListener(UdonBehaviour udonBehaviour, string MethodToCallName);

        /// <summary>
        /// Resizes the contact receiver to match the slider's current RectTransform size in world space.
        /// This runs automatically two frames after the slider is enabled. Call it yourself after changing the slider's
        /// size, its layout, or the canvas scale while the slider stays enabled. It forces an immediate layout rebuild,
        /// so avoid calling it every frame.
        /// </summary>
        public abstract void _UpdateContactSize();

        /// <summary>Backs <see cref="Value"/>'s getter.</summary>
        protected abstract float GetSliderValue();
        /// <summary>Backs <see cref="Value"/>'s setter.</summary>
        protected abstract void SetSliderValue(float value);
        /// <summary>Backs <see cref="NormalizedValue"/>'s getter.</summary>
        protected abstract float GetSliderNormalizedValue();
        /// <summary>Backs <see cref="NormalizedValue"/>'s setter.</summary>
        protected abstract void SetSliderNormalizedValue(float value);
        /// <summary>Backs <see cref="IsPressed"/>.</summary>
        protected abstract bool GetIsPressed();
    }
}
