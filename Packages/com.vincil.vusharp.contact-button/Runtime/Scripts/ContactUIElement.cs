
using System;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Data;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

namespace Vincil.VUSharp.UI.ContactButton
{
    /// <summary>
    /// Base class for every contact-driven user interface element in this package: elements on a world-space canvas
    /// (UI buttons, sliders, ...) and physical 3D buttons alike. It holds the settings every element shares
    /// (<see cref="Interactable"/>, <see cref="UseHaptics"/>, <see cref="UseContact"/>) and the listener helpers
    /// implementations use to fire events.
    /// <para>
    /// Players in VR use the element physically with their hands or fingers through a VRChat Contact Receiver.
    /// Players not in VR, or every player when <see cref="UseContact"/> is off, use the element's fallback input instead.
    /// </para>
    /// <para>
    /// Everything is local only (no networking). Events fire only on the client of the player who used the element,
    /// so sync any shared state yourself.
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public abstract class ContactUIElement : UdonSharpBehaviour
    {
        /// <summary>No hand could be identified from a contact's tags.</summary>
        protected const int HAND_NONE = 0;
        /// <summary>The contact belongs to the player's left hand or left fingers.</summary>
        protected const int HAND_LEFT = 1;
        /// <summary>The contact belongs to the player's right hand or right fingers.</summary>
        protected const int HAND_RIGHT = 2;

        [Tooltip("Sets if the element can be interacted with. A disabled element ignores contacts and its fallback input, and shows its disabled look.")]
        [SerializeField] bool interactable = true;
        /// <summary>
        /// Gets or sets whether the element can be used. When false, the element ignores contacts and its fallback
        /// input, and shows its disabled look.
        /// <para>
        /// If you set this to false while the element is pressed, it stays pressed until the player releases it. The release
        /// event still fires and the element then becomes disabled.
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
        [Tooltip("Sets if controller haptics should play when the element is used with contacts")]
        [SerializeField] bool useHaptics = true;
        /// <summary>
        /// Gets or sets whether controller vibrations play when the element is used with contacts.
        /// The vibration plays on the hand whose finger or hand contact touched the element. Contacts that aren't
        /// tagged as a hand or finger produce no vibration. Has no effect on fallback (Interact or UI-pointer) input.
        /// </summary>
        public bool UseHaptics
        {
            get => useHaptics;
            set => useHaptics = value;
        }
        [Tooltip("Sets if the element should use contacts. If not, it uses its fallback input (the classic collider \"Interact\" for 3D elements, the standard UI pointer for UI elements). Players not in VR always use the fallback input regardless of this setting.")]
        [SerializeField] bool useContact = true;
        /// <summary>
        /// Gets or sets whether VR players use the element with contacts (their hands and fingers).
        /// When false, the element uses its fallback input: the classic collider "Interact" for 3D elements and the
        /// standard UI pointer for UI elements. Players not in VR always use the fallback input regardless of this setting.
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

        /// <summary>
        /// Shared helper for implementations: adds a listener (a receiver and method name pair) to a pair of parallel lists.
        /// Rejects a null receiver, an empty method name, or a pair that is already registered, and logs a warning.
        /// </summary>
        /// <param name="eventName">Event name used in the warning, e.g. "OnClick".</param>
        /// <returns>True if the listener was added.</returns>
        protected bool AddListener(DataList receivers, DataList methodNames, UnityEngine.Object receiver, string methodName, string eventName)
        {
            if (receiver == null || string.IsNullOrEmpty(methodName))
            {
                Debug.LogWarning($"[ContactButton] Ignored an {eventName} listener on {gameObject.name} because its behaviour is missing or its method name is empty.", gameObject);
                return false;
            }
            if (IndexOfListener(receivers, methodNames, receiver, methodName) != -1)
            {
                Debug.LogWarning($"[ContactButton] {receiver.name}.{methodName} is already an {eventName} listener on {gameObject.name}; the duplicate was ignored.", gameObject);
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
        protected bool RemoveListener(DataList receivers, DataList methodNames, UnityEngine.Object receiver, string methodName)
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
        protected int IndexOfListener(DataList receivers, DataList methodNames, UnityEngine.Object receiver, string methodName)
        {
            for (int i = 0; i < receivers.Count; i++)
            {
                if ((UnityEngine.Object)receivers[i].Reference == receiver && methodNames[i].String == methodName)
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
                UnityEngine.Object receiver = (UnityEngine.Object)receiversSnapshot[i].Reference;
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
        /// Shared helper for implementations: returns which hand a contact belongs to (<see cref="HAND_LEFT"/>,
        /// <see cref="HAND_RIGHT"/>, or <see cref="HAND_NONE"/> when it isn't tagged as a hand or finger), from the
        /// contact's matching tags.
        /// </summary>
        protected int GetHandFromContactTags(string[] matchingTags)
        {
            if (matchingTags == null) return HAND_NONE;
            if (Array.IndexOf(matchingTags, "FingerR") >= 0 || Array.IndexOf(matchingTags, "HandR") >= 0) return HAND_RIGHT;
            if (Array.IndexOf(matchingTags, "Finger") >= 0 || Array.IndexOf(matchingTags, "Hand") >= 0) return HAND_LEFT;
            return HAND_NONE;
        }

        /// <summary>
        /// Shared helper for implementations: plays a controller vibration on the given hand, if <see cref="UseHaptics"/> is on
        /// and the hand is known. Does nothing for <see cref="HAND_NONE"/>.
        /// </summary>
        protected void PlayHapticsInHand(int hand, float duration, float amplitude, float frequency)
        {
            if (!UseHaptics || hand == HAND_NONE) return;
            Networking.LocalPlayer.PlayHapticEventInHand(hand == HAND_RIGHT ? VRC_Pickup.PickupHand.Right : VRC_Pickup.PickupHand.Left, duration, amplitude, frequency);
        }

        /// <summary>
        /// Called by <see cref="Interactable"/>'s setter. Implementations should enable or disable input and visuals,
        /// and defer the change while the element is pressed.
        /// </summary>
        protected abstract void SetInteractable(bool value);

        /// <summary>
        /// Called by <see cref="UseContact"/>'s setter. Implementations should switch between the contact receiver and
        /// the fallback input. Contacts are only used if the local player is in VR.
        /// </summary>
        protected abstract void SetIsUsingContact(bool value);
    }
}
