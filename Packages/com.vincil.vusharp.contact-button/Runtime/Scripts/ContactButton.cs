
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
    /// Players not in VR, or every player when <see cref="UseContact"/> is off, use the button's fallback input
    /// instead: the "Interact" collider for 3D buttons, or the standard UI Button for UI buttons.
    /// </para>
    /// <para>
    /// Everything is local only (no networking). Click and release events fire only on the client of the player
    /// who pressed the button, so sync any shared state yourself.
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public abstract class ContactButton : UdonSharpBehaviour
    {
        [Tooltip("Sets if the button can be interacted with. A disabled button ignores contacts and Interact and shows its disabled look.")]
        [SerializeField] bool interactable = true;
        /// <summary>
        /// Gets or sets whether the button can be pressed. When false, the button ignores contacts and
        /// Interact and shows its disabled look.
        /// <para>
        /// If you set this to false while the button is held down, the button stays pressed until the
        /// player releases it. The release event still fires and the button then becomes disabled.
        /// </para>
        /// </summary>
        public bool Interactable
        {
            get => interactable;
            set
            {
                interactable = value;
                SetInteractable(value);
            }
        }
        [Tooltip("Sets if controller haptics should play when the button is pressed or released with contacts")]
        [SerializeField] bool useHaptics = true;
        /// <summary>
        /// Gets or sets whether a controller vibration plays when the button is pressed or released with contacts.
        /// The vibration plays on the hand whose finger or hand contact did the pressing. Contacts that aren't
        /// tagged as a hand or finger produce no vibration. Has no effect on Interact or UI-pointer presses.
        /// </summary>
        public bool UseHaptics
        {
            get => useHaptics;
            set => useHaptics = value;
        }
        [Tooltip("Sets if the button should use contacts. If not, 3D buttons use the classic collider \"Interact\" and UI buttons use the standard UI Button pointer click. Players not in VR always use the non-contact method regardless of this setting.")]
        [SerializeField] bool useContact = true;
        /// <summary>
        /// Gets or sets whether VR players press the button with contacts (their hands and fingers).
        /// When false, 3D buttons use the classic collider "Interact" and UI buttons use the standard UI Button
        /// pointer click. Players not in VR always use the non-contact method regardless of this setting.
        /// Changes take effect immediately.
        /// </summary>
        public bool UseContact
        {
            get => useContact;
            set
            {
                useContact = value;
                SetIsUsingContact(value);
            }
        }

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

        /// <summary>
        /// Shared helper for implementations: adds a listener (a receiver and method name pair) to a pair of parallel lists.
        /// Rejects a null receiver, an empty method name, or a pair that is already registered, and logs a warning.
        /// </summary>
        /// <param name="eventName">Event name used in the warning, e.g. "OnClick".</param>
        /// <returns>True if the listener was added.</returns>
        protected bool AddListener(DataList receivers, DataList methodNames, Object receiver, string methodName, string eventName)
        {
            if (receiver == null || string.IsNullOrEmpty(methodName))
            {
                Debug.LogWarning($"[ContactButton] Ignored an {eventName} listener on button {gameObject.name} because its behaviour is missing or its method name is empty.", gameObject);
                return false;
            }
            if (IndexOfListener(receivers, methodNames, receiver, methodName) != -1)
            {
                Debug.LogWarning($"[ContactButton] {receiver.name}.{methodName} is already an {eventName} listener on button {gameObject.name}; the duplicate was ignored.", gameObject);
                return false;
            }
            receivers.Add(new DataToken(receiver));
            methodNames.Add(methodName);
            return true;
        }

        /// <summary>
        /// Shared helper for implementations: removes a listener (a receiver and method name pair) from a pair of parallel lists.
        /// </summary>
        /// <returns>True if the listener was found and removed.</returns>
        protected bool RemoveListener(DataList receivers, DataList methodNames, Object receiver, string methodName)
        {
            int index = IndexOfListener(receivers, methodNames, receiver, methodName);
            if (index == -1) return false;
            receivers.RemoveAt(index);
            methodNames.RemoveAt(index);
            return true;
        }

        /// <summary>
        /// Shared helper for implementations: returns the index of a listener (a receiver and method name pair), or -1 if it isn't registered.
        /// </summary>
        protected int IndexOfListener(DataList receivers, DataList methodNames, Object receiver, string methodName)
        {
            for (int i = 0; i < receivers.Count; i++)
            {
                if ((Object)receivers[i].Reference == receiver && methodNames[i].String == methodName)
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// Shared helper for implementations: calls every listener in the lists, newest first. It loops over a copy, so a listener
        /// may add or remove listeners while it runs. A listener removed during the event is skipped if it hasn't been called yet.
        /// Listeners whose behaviour has been destroyed are removed.
        /// </summary>
        protected void InvokeListeners(DataList receivers, DataList methodNames)
        {
            DataList receiversSnapshot = receivers.ShallowClone();
            DataList methodNamesSnapshot = methodNames.ShallowClone();
            for (int i = receiversSnapshot.Count - 1; i >= 0; i--)
            {
                Object receiver = (Object)receiversSnapshot[i].Reference;
                string methodName = methodNamesSnapshot[i].String;
                if (receiver == null)
                {
                    RemoveListener(receivers, methodNames, receiver, methodName);
                    continue;
                }
                if (IndexOfListener(receivers, methodNames, receiver, methodName) == -1) continue; // removed earlier in this event

                ((IUdonEventReceiver)receiver).SendCustomEvent(methodName);
            }
        }

        /// <summary>
        /// Called by <see cref="Interactable"/>'s setter. Implementations should enable or disable input and visuals,
        /// and defer the change while the button is held down.
        /// </summary>
        protected abstract void SetInteractable(bool value);

        /// <summary>
        /// Called by <see cref="UseContact"/>'s setter. Implementations should switch between the contact receiver and
        /// the fallback input. Contacts are only used if the local player is in VR.
        /// </summary>
        protected abstract void SetIsUsingContact(bool value);
    }
}
