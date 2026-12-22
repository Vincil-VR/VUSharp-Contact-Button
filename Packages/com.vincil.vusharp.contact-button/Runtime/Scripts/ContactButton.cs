
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Data;
using VRC.Udon;
using VRC.Udon.Common.Interfaces;

namespace Vincil.VUSharp.UI.ContactButton
{
    /// <summary>
    /// Base class for every contact button in this package. Reference this type (or <see cref="Contact3DButton"/> /
    /// <see cref="ContactUIButton"/>) from your own scripts to control a button and listen for its events.
    /// <para>
    /// Players in VR press the button physically with their hands or fingers through a VRChat Contact Receiver.
    /// Players not in VR, or every player when <see cref="ContactUIElement.UseContact"/> is off, use the button's fallback input
    /// instead: the "Interact" collider for 3D buttons, or the standard UI Button for UI buttons.
    /// <see cref="ContactUIElement.Interactable"/>, <see cref="ContactUIElement.UseHaptics"/> and
    /// <see cref="ContactUIElement.UseContact"/> are inherited from <see cref="ContactUIElement"/>.
    /// </para>
    /// <para>
    /// Everything is local only (no networking). Click and release events fire only on the client of the player
    /// who pressed the button, so sync any shared state yourself.
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public abstract class ContactButton : ContactUIElement
    {
        [Tooltip("Seconds after a release during which new contact presses are silently ignored. Stops one push from clicking twice when several fingers pass through the button. 0 turns it off. Only affects contacts, not Interact or the UI pointer.")]
        [SerializeField, Min(0f)] protected float clickCooldown = 0.1f;

        // Listeners assigned in the inspector. Each receiver is paired with the method name at the same index.
        // These arrays are copied into the runtime listener lists in Start(); edit them through the inspector, not at runtime.
        [SerializeField, HideInInspector] protected UdonBehaviour[] onClickEventReceiversArray;
        [SerializeField, HideInInspector] protected string[] onClickEventReceiverMethodNamesArray;

        [SerializeField, HideInInspector] protected UdonBehaviour[] onUnclickEventReceiversArray;
        [SerializeField, HideInInspector] protected string[] onUnclickEventReceiverMethodNamesArray;

        /// <summary>
        /// Registers a method to be called when the button is pressed (clicked).
        /// <para>
        /// The method is called locally with <c>SendCustomEvent</c>, so it must be public and take no parameters.
        /// A listener is identified by its behaviour plus its method name. If that pair is already registered for this event
        /// (including from the inspector), the duplicate is rejected and a warning is logged. A null behaviour or an empty
        /// method name is rejected the same way.
        /// </para>
        /// <para>
        /// Listeners are called in reverse order of registration. A listener whose behaviour has been destroyed is removed the
        /// next time the event fires. Use <see cref="RemoveOnClickListener(UdonSharpBehaviour, string)"/> to unregister.
        /// </para>
        /// </summary>
        /// <param name="udonSharpBehaviour">The behaviour that receives the event.</param>
        /// <param name="MethodToCallName">Name of the public method to call, ideally given with <c>nameof()</c>.</param>
        public abstract void AddOnClickListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName);
        /// <summary>
        /// Registers a method or custom event on a plain UdonBehaviour (such as an Udon Graph program) to be called when
        /// the button is pressed (clicked). See <see cref="AddOnClickListener(UdonSharpBehaviour, string)"/> for how listeners are called
        /// and when duplicates are rejected.
        /// </summary>
        /// <param name="udonBehaviour">The behaviour that receives the event.</param>
        /// <param name="MethodToCallName">Name of the public method or custom event to call.</param>
        public abstract void AddOnClickListener(UdonBehaviour udonBehaviour, string MethodToCallName);
        /// <summary>
        /// Registers a method to be called when the button is released (unclicked) after a press.
        /// The release event also fires if the button is disabled (GameObject or component) while held down.
        /// See <see cref="AddOnClickListener(UdonSharpBehaviour, string)"/> for how listeners are called and when duplicates are rejected.
        /// <para>
        /// Note: <see cref="ContactUIButton"/> only fires release events for contact presses. A UI pointer click
        /// fires the click event only.
        /// </para>
        /// </summary>
        /// <param name="udonSharpBehaviour">The behaviour that receives the event.</param>
        /// <param name="MethodToCallName">Name of the public method to call, ideally given with <c>nameof()</c>.</param>
        public abstract void AddOnReleaseListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName);
        /// <summary>
        /// Registers a method or custom event on a plain UdonBehaviour (such as an Udon Graph program) to be called when
        /// the button is released (unclicked) after a press. See <see cref="AddOnReleaseListener(UdonSharpBehaviour, string)"/> for details.
        /// </summary>
        /// <param name="udonBehaviour">The behaviour that receives the event.</param>
        /// <param name="MethodToCallName">Name of the public method or custom event to call.</param>
        public abstract void AddOnReleaseListener(UdonBehaviour udonBehaviour, string MethodToCallName);

        /// <summary>
        /// Unregisters a click listener that was added with <see cref="AddOnClickListener(UdonSharpBehaviour, string)"/> or in the inspector.
        /// The behaviour and method name must both match. Safe to call while the event is firing, including from inside the
        /// listener itself: a removed listener that hasn't been called yet won't be called.
        /// </summary>
        /// <param name="udonSharpBehaviour">The behaviour the listener was registered with.</param>
        /// <param name="MethodToCallName">The method name the listener was registered with.</param>
        /// <returns>True if the listener was found and removed; false if it wasn't registered.</returns>
        public abstract bool RemoveOnClickListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName);
        /// <summary>
        /// Unregisters a click listener on a plain UdonBehaviour. See <see cref="RemoveOnClickListener(UdonSharpBehaviour, string)"/>.
        /// </summary>
        /// <param name="udonBehaviour">The behaviour the listener was registered with.</param>
        /// <param name="MethodToCallName">The method or custom event name the listener was registered with.</param>
        /// <returns>True if the listener was found and removed; false if it wasn't registered.</returns>
        public abstract bool RemoveOnClickListener(UdonBehaviour udonBehaviour, string MethodToCallName);
        /// <summary>
        /// Unregisters a release listener that was added with <see cref="AddOnReleaseListener(UdonSharpBehaviour, string)"/> or in the inspector.
        /// See <see cref="RemoveOnClickListener(UdonSharpBehaviour, string)"/> for matching rules and removal during an event.
        /// </summary>
        /// <param name="udonSharpBehaviour">The behaviour the listener was registered with.</param>
        /// <param name="MethodToCallName">The method name the listener was registered with.</param>
        /// <returns>True if the listener was found and removed; false if it wasn't registered.</returns>
        public abstract bool RemoveOnReleaseListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName);
        /// <summary>
        /// Unregisters a release listener on a plain UdonBehaviour. See <see cref="RemoveOnClickListener(UdonSharpBehaviour, string)"/>.
        /// </summary>
        /// <param name="udonBehaviour">The behaviour the listener was registered with.</param>
        /// <param name="MethodToCallName">The method or custom event name the listener was registered with.</param>
        /// <returns>True if the listener was found and removed; false if it wasn't registered.</returns>
        public abstract bool RemoveOnReleaseListener(UdonBehaviour udonBehaviour, string MethodToCallName);

    }
}
