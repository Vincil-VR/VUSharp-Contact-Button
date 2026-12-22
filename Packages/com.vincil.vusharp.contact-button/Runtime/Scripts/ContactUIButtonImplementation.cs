
using System;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.Dynamics;
using VRC.SDK3.Data;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;
using VRC.Udon;
using VRC.Udon.Common.Interfaces;

namespace Vincil.VUSharp.UI.ContactButton
{
    /// <summary>
    /// Concrete <see cref="ContactUIButton"/>. Don't reference this type directly; use <see cref="ContactUIButton"/> or <see cref="ContactButton"/>.
    /// <para>
    /// Contact mode (VR + <see cref="ContactButton.UseContact"/>): the box receiver starts at the button's face and extends
    /// <see cref="ContactUIButton.contactDepthBehind"/> meters behind it (see <see cref="_UpdateContactSize"/>). The first local-player sender to enter from the front clicks the button. The button
    /// releases when the last sender leaves. There's no press-depth tracking. A sender that enters within
    /// <see cref="ContactButton.clickCooldown"/> seconds of a release is ignored until it leaves and enters again.
    /// </para>
    /// <para>
    /// Every time the button is enabled, contacts are blocked for 0.5 seconds. This stops a hand that is already over the
    /// button when a menu opens from clicking it straight away.
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    internal class ContactUIButtonImplementation : ContactUIButton
    {

        Button _uiButton;
        Button uiButton
        {
            get
            {
                if (_uiButton == null)
                {
                    _uiButton = GetComponent<Button>();
                    if (_uiButton == null)
                    {
                        Debug.LogError($"[ContactButton] Couldn't find a UI Button!", gameObject);
                    }
                }
                return _uiButton;
            }
        }

        VRCContactReceiver _contactReceiver;
        VRCContactReceiver contactReceiver
        {
            get
            {
                if (_contactReceiver == null)
                {
                    _contactReceiver = GetComponent<VRCContactReceiver>();
                    if (_contactReceiver == null)
                    {
                        Debug.LogError($"[ContactButton] Couldn't find a Conctact Receiver!", gameObject);
                    }
                }
                return _contactReceiver;
            }
        }

        DataList onClickEventReceivers = new DataList();
        DataList onClickEventReceiverMethodNames = new DataList();

        DataList onUnclickEventReceivers = new DataList();
        DataList onUnclickEventReceiverMethodNames = new DataList();

        //ContactSenderProxy contactSenderToTrack;
        // Local-player contact senders currently touching the button (ContactSenderProxy references). The button stays clicked while this list is non-empty.
        DataList contactSendersInContact = new DataList();

        //bool isTrackingContact = false;

        bool isClicked = false;
        double lastReleaseTime = double.MinValue; // Time.timeSinceLevelLoad of the last release; presses within clickCooldown of it are ignored

        bool isInVR = false;
        bool isUsingContact = false;

        // OnEnable cooldown state: while isContactDisabledInternally is true, the receiver is kept off even if the button is interactable.
        bool isContactDisabledInternally = false;
        double timeToEnableContactButton = 0; // Time.timeSinceLevelLoad at which the cooldown ends; pushed back if the button is re-enabled during the cooldown
        bool isInOnEnableCooldown = false; // true while a _EndEnabledContactButtonCooldown call is scheduled

        //bool needsDisabling = false;

        readonly Vector3 buttonLocalFrontDirection = Vector3.back; // Local direction the button's face points (toward the player); used to reject contacts that enter from behind

        // The UI Button's original normal and disabled colors. In contact mode, the button is set to non-interactable and its
        // disabledColor is swapped between these and pressedColor to fake the normal and pressed looks.
        Color buttonBaseColor;
        Color buttonDisabledColor;


        readonly float buttonClickSensitivity = 0.001f; // How far (local units) the contact receiver box that _UpdateContactSize builds sticks out in front of the button's face

        void Start()
        {
            isInVR = Networking.LocalPlayer.IsUserInVR();

            buttonBaseColor = uiButton.colors.normalColor;
            buttonDisabledColor = uiButton.colors.disabledColor;

            //if(uiButton.transition != Selectable.Transition.ColorTint)
            //{
            //    Debug.LogWarning("[ContactButton] UI Contact button is attatched to a button with a transition not set to Color Tint.  Non-Color Tint transitions might not work as expected.");
            //}

            InitializeInspectorListeners();

            isUsingContact = UseContact && isInVR;
            SetInteractable(Interactable);

            //_UpdateContactSize();
        }

        private void OnEnable()
        {
            isContactDisabledInternally = true;
            contactReceiver.enabled = false;
            timeToEnableContactButton = Time.timeSinceLevelLoadAsDouble + .5;
            if (!isInOnEnableCooldown)
            {
                isInOnEnableCooldown = true;
                SendCustomEventDelayedSeconds(nameof(_EndEnabledContactButtonCooldown), .5f);
            }

            //Debug.LogError($"[{gameObject.name}] Check if should updating contact size");
            if (!hasDelayUpdateContactSizeQueued)
            {
                //Debug.LogError($"[{gameObject.name}] Queue updating contact size");
                hasDelayUpdateContactSizeQueued = true;
                SendCustomEventDelayedFrames(nameof(_DelayUpdateContactSize), 2);
            }
        }

        bool hasDelayUpdateContactSizeQueued = false;
        /// <summary>
        /// Internal: scheduled two frames after OnEnable so that the canvas layout has settled before <see cref="_UpdateContactSize"/>
        /// measures the button. Only public so that <c>SendCustomEventDelayedFrames</c> can call it; do not call.
        /// </summary>
        public void _DelayUpdateContactSize()
        {
            _UpdateContactSize();
            hasDelayUpdateContactSizeQueued = false;
        }

        private void OnDisable()
        {
            if (isClicked)
            {
                OnUnclicked();
            }
            //contactSendersInContact = null;
            contactSendersInContact.Clear();
        }

        /// <summary>
        /// Internal: ends the OnEnable contact cooldown, or reschedules itself if the button was re-enabled and the cooldown was
        /// extended. Only public so that <c>SendCustomEventDelayedSeconds</c> can call it; do not call.
        /// </summary>
        public void _EndEnabledContactButtonCooldown()
        {
            if(Time.timeSinceLevelLoadAsDouble >= timeToEnableContactButton)
            {
                isContactDisabledInternally = false;
                SetInteractable(Interactable); // re-enables only when interactable; a button disabled while hidden stays disabled
                isInOnEnableCooldown = false;
            }
            else
            {
                SendCustomEventDelayedSeconds(nameof(_EndEnabledContactButtonCooldown), (float)(timeToEnableContactButton - Time.timeSinceLevelLoadAsDouble));
            }
            
        }

        bool areInspectorListenersInitialized = false;
        /// <summary>
        /// Copies the listeners assigned in the inspector into the runtime lists, once. Called from Start and from every
        /// Add/Remove method, so that listeners added or removed by other scripts before this button's Start still interact
        /// correctly with the inspector ones.
        /// </summary>
        private void InitializeInspectorListeners()
        {
            if (areInspectorListenersInitialized) return;
            areInspectorListenersInitialized = true;

            if (onClickEventReceiversArray != null)
            {
                for (int i = 0; i < onClickEventReceiversArray.Length; i++)
                {
                    AddListener(onClickEventReceivers, onClickEventReceiverMethodNames, onClickEventReceiversArray[i], onClickEventReceiverMethodNamesArray[i], "OnClick");
                }
            }

            if (onUnclickEventReceiversArray != null)
            {
                for (int i = 0; i < onUnclickEventReceiversArray.Length; i++)
                {
                    AddListener(onUnclickEventReceivers, onUnclickEventReceiverMethodNames, onUnclickEventReceiversArray[i], onUnclickEventReceiverMethodNamesArray[i], "OnRelease");
                }
            }
        }

        public override void AddOnClickListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onClickEventReceivers, onClickEventReceiverMethodNames, udonSharpBehaviour, MethodToCallName, "OnClick");
        }

        public override void AddOnClickListener(UdonBehaviour udonBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onClickEventReceivers, onClickEventReceiverMethodNames, udonBehaviour, MethodToCallName, "OnClick");
        }

        public override void AddOnReleaseListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onUnclickEventReceivers, onUnclickEventReceiverMethodNames, udonSharpBehaviour, MethodToCallName, "OnRelease");
        }

        public override void AddOnReleaseListener(UdonBehaviour udonBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onUnclickEventReceivers, onUnclickEventReceiverMethodNames, udonBehaviour, MethodToCallName, "OnRelease");
        }

        public override bool RemoveOnClickListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onClickEventReceivers, onClickEventReceiverMethodNames, udonSharpBehaviour, MethodToCallName);
        }

        public override bool RemoveOnClickListener(UdonBehaviour udonBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onClickEventReceivers, onClickEventReceiverMethodNames, udonBehaviour, MethodToCallName);
        }

        public override bool RemoveOnReleaseListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onUnclickEventReceivers, onUnclickEventReceiverMethodNames, udonSharpBehaviour, MethodToCallName);
        }

        public override bool RemoveOnReleaseListener(UdonBehaviour udonBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onUnclickEventReceivers, onUnclickEventReceiverMethodNames, udonBehaviour, MethodToCallName);
        }

        public override void _UpdateContactSize()
        {
            RectTransform rectTransform = GetComponent<RectTransform>();
            if (rectTransform == null)
            {
                Debug.LogError("[ContactButton] UI contact button isn't attatched to a rectTransform and cannot resize itself properly!");
                return;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);
            // Get the corners of the RectTransform in world space
            Vector3[] corners = new Vector3[4];
            rectTransform.GetWorldCorners(corners);

            // Calculate the width and height in world space
            float worldWidth = Vector3.Distance(corners[0], corners[3]);
            float worldHeight = Vector3.Distance(corners[0], corners[1]);

            Vector3 lossyScale = transform.lossyScale;
            float depthScale = Mathf.Abs(lossyScale.z) > 1e-6f ? Mathf.Abs(lossyScale.z) : Mathf.Abs(lossyScale.x); // world canvases sometimes leave z unscaled or zero

            float xSize = worldWidth / Mathf.Abs(lossyScale.x);
            float ySize = worldHeight / Mathf.Abs(lossyScale.y);
            float depthBehind = Mathf.Max(contactDepthBehind / depthScale, buttonClickSensitivity);

            // Center the box on the rect, which isn't the pivot when the pivot is off-center. Local +Z is behind the face.
            Rect rect = rectTransform.rect;
            contactReceiver.position = new Vector3(rect.center.x, rect.center.y, (depthBehind - buttonClickSensitivity) / 2);
            contactReceiver.size = new Vector3(xSize, ySize, buttonClickSensitivity + depthBehind);
            //contactReceiver.height = Mathf.Max(xSize, ySize);
            //contactReceiver.radius = Mathf.Min(xSize, ySize) / 2;
            //if (xSize > ySize)
            //{
            //    contactReceiver.rotation = Quaternion.Euler(0f, 0f, 90f);
            //}
            //else
            //{
            //    contactReceiver.rotation = Quaternion.identity;
            //}
            contactReceiver.ApplyConfigurationChanges();
        }

        protected override void SetInteractable(bool value)
        {
            if (!isClicked)
            {
                EnableButton(value);
            }
        }

        protected override void SetIsUsingContact(bool value)
        {
            isUsingContact = value && isInVR;
            UpdateColliderOrContactActive();
        }

        //public void _TrackContactSenderLoop()
        //{
        //    if (contactSendersInContact != null && contactSendersInContact.isValid)
        //    {
        //        Vector3 heading = contactSendersInContact.position - transform.position;

        //        Vector3 worldAxisDirection = transform.TransformDirection(buttonLocalFrontDirection);

        //        float signedDistance = Vector3.Dot(heading, worldAxisDirection);

        //        if (!isClicked && signedDistance <= buttonClickSensitivity)
        //        {
        //            if (UseHaptics && isUsingFinger)
        //            {
        //                if (isUsingRightFinger)
        //                {
        //                    Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.3f, 0.4f, .5f);
        //                }
        //                else
        //                {
        //                    Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.3f, 0.4f, .5f);
        //                }

        //            }
        //            OnClicked();
        //        }
        //        else if (isClicked && signedDistance >= buttonReleaseSensitivity)
        //        {
        //            if (UseHaptics && isUsingFinger)
        //            {
        //                if (isUsingRightFinger)
        //                {
        //                    Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.1f, 0.25f, 0.25f);
        //                }
        //                else
        //                {
        //                    Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.1f, 0.25f, 0.25f);
        //                }

        //            }
        //            OnUnclicked();
        //        }

        //        SendCustomEventDelayedFrames(nameof(_TrackContactSenderLoop), 1);
        //    }
        //    else
        //    {
        //        isTrackingContact = false;
        //    }
        //}

        private void EnableButton(bool value)
        {
            if (value)
            {
                UpdateColliderOrContactActive();
            }
            else
            {
                contactReceiver.enabled = false;
                var colors = uiButton.colors;
                colors.disabledColor = buttonDisabledColor;
                //contactSendersInContact = null;
                contactSendersInContact.Clear();
                uiButton.colors = colors;
                uiButton.interactable = false;
            }
        }

        private void UpdateColliderOrContactActive()
        {
            if (isUsingContact)
            {
                if (!isContactDisabledInternally)
                {
                    contactReceiver.enabled = true;
                }                
                var colors = uiButton.colors;
                colors.disabledColor = buttonBaseColor;
                uiButton.colors = colors;
                uiButton.interactable = false;
            }
            else
            {
                contactReceiver.enabled = false;
                var colors = uiButton.colors;
                colors.disabledColor = buttonDisabledColor;
                uiButton.colors = colors;
                uiButton.interactable = true;
            }
        }

        private void OnClicked()
        {
            isClicked = true;
            if (isUsingContact)
            {
                var colors = uiButton.colors;
                colors.disabledColor = colors.pressedColor;
                uiButton.colors = colors;
            }
            InvokeListeners(onClickEventReceivers, onClickEventReceiverMethodNames);
        }

        private void OnUnclicked()
        {
            isClicked = false;
            lastReleaseTime = Time.timeSinceLevelLoadAsDouble;
            var colors = uiButton.colors;
            if (isUsingContact)
            {
                colors.disabledColor = buttonBaseColor;
            }
            else
            {
                colors.disabledColor = buttonDisabledColor;
            }
            uiButton.colors = colors;
            InvokeListeners(onUnclickEventReceivers, onUnclickEventReceiverMethodNames);

            if (Interactable)
            {

            }
            else
            {
                EnableButton(false);
            }
        }

        /// <summary>
        /// Internal: wired to the UI Button's OnClick in the prefab and used for pointer (non-contact) clicks. Fires click listeners
        /// only. A pointer click has no separate release, so release listeners are not called. Do not call.
        /// </summary>
        public void _OnUIButtonClicked()
        {
            InvokeListeners(onClickEventReceivers, onClickEventReceiverMethodNames);
        }

        /// <summary>
        /// VRChat event: records a local-player sender that touched the button from the front. If the button isn't already clicked,
        /// it plays haptics and fires click listeners. Senders from other players, or ones entering from behind, are ignored. Do not call.
        /// </summary>
        public override void OnContactEnter(ContactEnterInfo contactInfo)
        {
            if (!isInVR) return; // The contact receiver is only meant for VR players, so ignore contact events otherwise

            //if (!isTrackingContact && Interactable && isUsingContact)
            if (Interactable && isUsingContact)
            {
                ContactSenderProxy contactSender = contactInfo.contactSender;
                if (contactSender.isValid && contactSender.player != null && contactSender.player.isLocal && !contactSendersInContact.Contains(new DataToken(contactSender)))
                {
                    //determin if the contact is coming from the front or back of the button; if it is coming from behind, disregard it
                    Vector3 heading = contactSender.position - transform.position;
                    Vector3 worldAxisDirection = transform.TransformDirection(buttonLocalFrontDirection);
                    float signedDistance = Vector3.Dot(heading, worldAxisDirection);
                    if (signedDistance < 0) return; // Contact is coming from behind the button, disregard it

                    // Too soon after the last release: most likely the next finger of the same push, so drop it
                    if (!isClicked && Time.timeSinceLevelLoadAsDouble - lastReleaseTime < clickCooldown) return;

                    contactSendersInContact.Add(new DataToken(contactSender));

                    //string[] matchingTags = contactInfo.matchingTags;
                    //isUsingFinger = Array.IndexOf(contactInfo.matchingTags, "Finger") >= 0;
                    //if (isUsingFinger)
                    //{
                    //    isUsingRightFinger = Array.IndexOf(contactInfo.matchingTags, "FingerR") >= 0;
                    //}

                    if (!isClicked)
                    {
                        if (UseHaptics)
                        {
                            string[] matchingTags = contactInfo.matchingTags;
                            if (Array.IndexOf(contactInfo.matchingTags, "Finger") >= 0 || Array.IndexOf(contactInfo.matchingTags, "Hand") >= 0)
                            {
                                if (Array.IndexOf(contactInfo.matchingTags, "FingerR") >= 0 || Array.IndexOf(contactInfo.matchingTags, "HandR") >= 0)
                                {
                                    Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.3f, 0.4f, .5f);
                                }
                                else
                                {
                                    Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.3f, 0.4f, .5f);
                                }
                            }
                        }
                        OnClicked();
                    }


                    //isTrackingContact = true;
                    //_TrackContactSenderLoop();
                }
            }
        }
        /// <summary>
        /// VRChat event: removes the sender that left. When the last one leaves while the button is clicked, it plays haptics and fires release listeners. Do not call.
        /// </summary>
        public override void OnContactExit(ContactExitInfo contactInfo)
        {
            if (!isInVR) return; // The contact receiver is only meant for VR players, so ignore contact events otherwise

            if(contactSendersInContact.Remove(new DataToken(contactInfo.contactSender)))
            {
                if(contactSendersInContact.Count == 0 && isClicked)
                {
                    if (UseHaptics)
                    {
                        string[] matchingTags = contactInfo.matchingTags;
                        if (Array.IndexOf(contactInfo.matchingTags, "Finger") >= 0 || Array.IndexOf(contactInfo.matchingTags, "Hand") >= 0)
                        {
                            if (Array.IndexOf(contactInfo.matchingTags, "FingerR") >= 0 || Array.IndexOf(contactInfo.matchingTags, "HandR") >= 0)
                            {
                                Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.1f, 0.25f, 0.25f);
                            }
                            else
                            {
                                Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.1f, 0.25f, 0.25f);
                            }
                        }
                    }
                    OnUnclicked();
                }
            }

            //if (contactInfo.contactSender == contactSendersInContact)
            //{
            //    if (isClicked)
            //    {
            //        OnUnclicked();
            //    }
            //    contactSendersInContact = null;
            //}
        }
    }
}
