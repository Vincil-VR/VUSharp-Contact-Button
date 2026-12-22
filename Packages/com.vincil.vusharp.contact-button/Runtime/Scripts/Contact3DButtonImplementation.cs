
using System;
using UdonSharp;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Data;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;
using VRC.Udon;
using VRC.Udon.Common.Interfaces;

namespace Vincil.VUSharp.UI.ContactButton
{
    /// <summary>
    /// Concrete <see cref="Contact3DButton"/>. Don't reference this type directly; use <see cref="Contact3DButton"/> or <see cref="ContactButton"/>.
    /// <para>
    /// Contact mode (VR + <see cref="ContactButton.UseContact"/>): local-player senders that enter the box receiver from the front
    /// are tracked every frame. The deepest one decides the press depth, which comes from
    /// <c>VRCContactReceiver.CalculateProximity</c>. The receiver's "Use Face Proximity" option must be ticked so
    /// proximity runs from 0 at the front (-Z) face to 1 at the back (+Z) face. The button clicks once that depth reaches
    /// <see cref="buttonClickDepthPercentage"/> and releases once it drops to <see cref="buttonReleaseDepthPercentage"/> or the last sender leaves.
    /// A press that reaches the click depth within <see cref="ContactButton.clickCooldown"/> seconds of a release is ignored until it comes back out.
    /// </para>
    /// <para>
    /// Interact mode (desktop, or contacts off): Interact plays the Animator's "Interact" trigger. The click animation then
    /// calls the animation-event methods below to fire click, release and end-of-animation.
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    internal class Contact3DButtonImplementation : Contact3DButton
    {
        GameObject _clickableButton;
        GameObject clickableButton
        {
            get
            {
                if (_clickableButton == null)
                {
                    _clickableButton = transform.Find("ButtonClickable").gameObject;
                    if (_clickableButton == null)
                    {
                        Debug.LogError($"[ContactButton] Couldn't find a child named ButtonClickable on button {gameObject.name}! This will break the button!", gameObject);
                    }
                }
                return _clickableButton;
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
                        Debug.LogError($"[ContactButton] Couldn't find a VRCContactReceiver!", gameObject);
                    }
                }
                return _contactReceiver;
            }
        }

        Renderer _buttonRenderer;
        Renderer buttonRenderer
        {
            get
            {
                if (_buttonRenderer == null && clickableButton != null)
                {
                    _buttonRenderer = clickableButton.GetComponent<Renderer>();
                    if (_buttonRenderer == null)
                    {
                        Debug.LogError($"[ContactButton] Couldn't find a Renderer on the ButtonClickable child of button {gameObject.name}! This will break the button!", gameObject);
                    }
                }
                return _buttonRenderer;
            }
        }

        Collider _interactableCollider;
        Collider interactableCollider
        {
            get
            {
                if (_interactableCollider == null)
                {
                    _interactableCollider = GetComponent<Collider>();
                    if (_interactableCollider == null)
                    {
                        Debug.LogError($"[ContactButton] Couldn't find a Collider on button {gameObject.name}! This will break the button!", gameObject);
                    }
                }
                return _interactableCollider;
            }
        }

        Animator _buttonAnimator;
        Animator buttonAnimator
        {
            get
            {
                if (_buttonAnimator == null)
                {
                    _buttonAnimator = GetComponent<Animator>();
                    if (_buttonAnimator == null)
                    {
                        Debug.LogError($"[ContactButton] Couldn't find an Animator on button {gameObject.name}! This will break the button!", gameObject);
                    }
                }
                return _buttonAnimator;
            }
        }

        MaterialPropertyBlock _enabledMaterialPropertyBlock;
        MaterialPropertyBlock enabledMaterialPropertyBlock
        {
            get
            {
                if (_enabledMaterialPropertyBlock == null)
                {
                    _enabledMaterialPropertyBlock = new MaterialPropertyBlock();
                    _enabledMaterialPropertyBlock.SetColor("_Color", Color.black);
                    _enabledMaterialPropertyBlock.SetColor("_EmissionColor", enabledEmissiveColor);
                }
                return _enabledMaterialPropertyBlock;
            }
        }

        MaterialPropertyBlock _pressedMaterialPropertyBlock;
        MaterialPropertyBlock pressedMaterialPropertyBlock
        {
            get
            {
                if (_pressedMaterialPropertyBlock == null)
                {
                    _pressedMaterialPropertyBlock = new MaterialPropertyBlock();
                    _pressedMaterialPropertyBlock.SetColor("_Color", Color.black);
                    _pressedMaterialPropertyBlock.SetColor("_EmissionColor", pressedEmissiveColor);
                }
                return _pressedMaterialPropertyBlock;
            }
        }

        DataList onClickEventReceivers = new DataList();
        DataList onClickEventReceiverMethodNames = new DataList();

        DataList onUnclickEventReceivers = new DataList();
        DataList onUnclickEventReceiverMethodNames = new DataList();

        //ContactSenderProxy contactSendersToTrack;
        // Local-player contact senders currently inside the receiver (ContactSenderProxy references), and in parallel which hand
        // each belongs to, used to pick the hand for haptics. The two lists must always be added to and removed from together.
        DataList contactSendersToTrack = new DataList();
        DataList contactSendersToTrackHandType = new DataList(); // 0: no hand; 1: left hand; 2: right hand
        //bool isUsingFinger = false;
        //bool isUsingRightFinger = false;

        bool isTrackingContact = false;

        bool isClicked = false;
        double lastReleaseTime = double.MinValue; // Time.timeSinceLevelLoad of the last release; presses within clickCooldown of it are ignored
        bool isPressIgnored = false; // true while a press dropped by the cooldown is still held in, so it doesn't click once the cooldown ends

        bool isInVR = false;
        bool isUsingContact = false;

        bool isPlayingClickAnimation = false;

        //bool needsDisabling = false;

        int _buttonHighlightMaterialIndex = -1;
        int buttonHighlightMaterialIndex
        {
            get
            {
                if (_buttonHighlightMaterialIndex == -1)
                {
                    for (int i = 0; i < buttonRenderer.sharedMaterials.Length; i++)
                    {
                        if (buttonRenderer.sharedMaterials[i].name == "ButtonHighlight")
                        {
                            _buttonHighlightMaterialIndex = i;
                        }
                    }

                    if (buttonHighlightMaterialIndex == -1)
                    {
                        Debug.LogError($"[ContactButton] Couldn't find a material named ButtonHighlight on the ButtonClickable renderer for button {gameObject.name}!  This will break highlighting!", gameObject);
                        _buttonHighlightMaterialIndex = 0;
                    }
                }
                return _buttonHighlightMaterialIndex;
            }
        }

        // Local direction the button's face points (toward the player). Used to reject contacts that enter from behind and to move
        // ButtonClickable. Note: the press depth itself comes from the receiver's face proximity, which always measures along the
        // box's Z axis, so changing this alone won't re-orient the button.
        readonly Vector3 buttonLocalFrontDirection = Vector3.back;


        /// <summary>
        /// How far into the receiver box (0 = front face, 1 = back face) the deepest sender must go before the button clicks.
        /// Should be greater than <see cref="buttonReleaseDepthPercentage"/> and no greater than <see cref="buttonMaxPressDepthPercentage"/>.
        /// </summary>
        [Tooltip("How far into the contact receiver box (0 = front face, 1 = back face) a finger must push before the button clicks. Keep this above the release depth and at or below the max press depth.")]
        [SerializeField, Range(0f, 1f)] float buttonClickDepthPercentage = 0.3f;
        /// <summary>
        /// Once clicked, the button releases when the deepest sender comes back out to this depth (0 = front face, 1 = back face).
        /// Keep it below <see cref="buttonClickDepthPercentage"/> so that small finger jitter doesn't toggle the button.
        /// </summary>
        [Tooltip("Once clicked, the button releases when the finger comes back out to this depth (0 = front face, 1 = back face). Keep this below the click depth so finger jitter doesn't re-trigger the button.")]
        [SerializeField, Range(0f, 1f)] float buttonReleaseDepthPercentage = 0.2f;
        /// <summary>
        /// The deepest the button can be pushed (0 = front face, 1 = back face). The press depth is clamped to this value,
        /// which limits how far ButtonClickable visually travels. Must be at least <see cref="buttonClickDepthPercentage"/>, or the button can never click.
        /// </summary>
        [Tooltip("The furthest the button can be pushed in (0 = front face, 1 = back face). This limits how far the button visually moves. Must be at least the click depth, or the button can never click.")]
        [SerializeField, Range(0f, 1f)] float buttonMaxPressDepthPercentage = 0.44f;
        //float buttonClickDepth = 0.015f;
        //float buttonReleaseDepth = 0.010f;
        //float buttonMaxPressDepth = 0.022f;
        
        //float buttonThickness = 0.05f;
        

        void Start()
        {
            isInVR = Networking.LocalPlayer.IsUserInVR();

            buttonAnimator.speed = 2f; // Speed up the animation so that it feels more responsive; the default animation is pretty slow otherwise
            buttonAnimator.enabled = !(isInVR && UseContact);

            InitializeInspectorListeners();

            //buttonThickness = contactReceiver.size.z / transform.lossyScale.z;
            //buttonClickDepth = buttonThickness * buttonClickDepthPercentage;
            //buttonReleaseDepth = buttonThickness * buttonReleaseDepthPercentage;
            //buttonMaxPressDepth = buttonThickness * buttonMaxPressDepthPercentage;

            isUsingContact = UseContact && isInVR;
            SetInteractable(Interactable);
        }

        private void OnDisable()
        {
            if (isClicked)
            {
                OnUnclicked();
            }
            isTrackingContact = false;
            isPressIgnored = false;
            //contactSendersToTrack = null;
            contactSendersToTrack.Clear();
            contactSendersToTrackHandType.Clear();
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

        public override void AddOnClickListener(UdonSharpBehaviour udonSharpBehaviour, string methodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onClickEventReceivers, onClickEventReceiverMethodNames, udonSharpBehaviour, methodToCallName, "OnClick");
        }

        public override void AddOnClickListener(UdonBehaviour udonBehaviour, string methodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onClickEventReceivers, onClickEventReceiverMethodNames, udonBehaviour, methodToCallName, "OnClick");
        }

        public override void AddOnReleaseListener(UdonSharpBehaviour udonSharpBehaviour, string methodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onUnclickEventReceivers, onUnclickEventReceiverMethodNames, udonSharpBehaviour, methodToCallName, "OnRelease");
        }

        public override void AddOnReleaseListener(UdonBehaviour udonBehaviour, string methodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onUnclickEventReceivers, onUnclickEventReceiverMethodNames, udonBehaviour, methodToCallName, "OnRelease");
        }

        public override bool RemoveOnClickListener(UdonSharpBehaviour udonSharpBehaviour, string methodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onClickEventReceivers, onClickEventReceiverMethodNames, udonSharpBehaviour, methodToCallName);
        }

        public override bool RemoveOnClickListener(UdonBehaviour udonBehaviour, string methodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onClickEventReceivers, onClickEventReceiverMethodNames, udonBehaviour, methodToCallName);
        }

        public override bool RemoveOnReleaseListener(UdonSharpBehaviour udonSharpBehaviour, string methodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onUnclickEventReceivers, onUnclickEventReceiverMethodNames, udonSharpBehaviour, methodToCallName);
        }

        public override bool RemoveOnReleaseListener(UdonBehaviour udonBehaviour, string methodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onUnclickEventReceivers, onUnclickEventReceiverMethodNames, udonBehaviour, methodToCallName);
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

        /// <summary>
        /// Internal: runs once per frame while senders are inside the receiver. Each pass finds the deepest sender, fires click
        /// or release when the depth crosses the thresholds, and moves ButtonClickable to match. The loop stops itself when no
        /// senders are left. Only public so that <c>SendCustomEventDelayedFrames</c> can reschedule it; do not call.
        /// </summary>
        public void _TrackContactSenderLoop()
        {
            //if (contactSendersToTrack != null && contactSendersToTrack.isValid)
            if (contactSendersToTrack.Count != 0)
            {
                float deepestPressPercentage = float.MinValue;
                int indexOfDeepest = 0;
                for (int i = contactSendersToTrack.Count - 1; i >= 0; i--)
                {
                    ContactSenderProxy contactSender = (ContactSenderProxy)contactSendersToTrack[i].Reference;
                    if (contactSender != null && contactSender.isValid)
                    {
                        float pressDepth = contactReceiver.CalculateProximity(contactSender);
                        if (pressDepth > deepestPressPercentage)
                        {
                            deepestPressPercentage = pressDepth;
                            indexOfDeepest = i;
                        }
                    }
                    else
                    {
                        contactSendersToTrack.RemoveAt(i);
                        contactSendersToTrackHandType.RemoveAt(i);
                    }
                }
                if (contactSendersToTrack.Count == 0)
                {
                    // Every sender became invalid without an exit event (e.g. an avatar change), so end the press here
                    clickableButton.transform.localPosition = Vector3.zero;
                    isTrackingContact = false;
                    isPressIgnored = false;
                    if (isClicked)
                    {
                        OnUnclicked();
                    }
                    return;
                }


                //Vector3 heading = contactSendersToTrack.position - transform.position;

                //Vector3 worldAxisDirection = transform.TransformDirection(buttonLocalFrontDirection);

                //float signedDistance = Vector3.Dot(heading, worldAxisDirection);

                //assumes the button's local z axis is the axis that gets pressed; also assumes uniform scaling or that the button's thickness is only scaled by the local z scale
                //if these assumptions are not true, the button's behavior may be inconsistent with the visual representation
                //signedDistance /= transform.lossyScale.z;

                deepestPressPercentage = Mathf.Clamp(deepestPressPercentage, 0, buttonMaxPressDepthPercentage);


                if (deepestPressPercentage <= buttonReleaseDepthPercentage)
                {
                    isPressIgnored = false;
                }
                else if (!isClicked && deepestPressPercentage >= buttonClickDepthPercentage && Time.timeSinceLevelLoadAsDouble - lastReleaseTime < clickCooldown)
                {
                    isPressIgnored = true; // Too soon after the last release: most likely the next finger of the same push, so drop it
                }

                //float buttonPressDepth = Mathf.Clamp(buttonThickness - deepestPressPercentage, 0, buttonMaxPressDepth);
                
                //if (!isClicked && buttonPressDepth >= buttonClickDepth)
                if (!isClicked && !isPressIgnored && deepestPressPercentage >= buttonClickDepthPercentage)
                {
                    //if (UseHaptics && isUsingFinger)
                    if (UseHaptics)
                    {
                        switch (contactSendersToTrackHandType[indexOfDeepest].Int)
                        {
                            case 2: // right hand
                                Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.3f, 0.4f, .5f);
                                break;
                            case 1: // left hand
                                Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.3f, 0.4f, .5f);
                                break;
                        }
                        //if (isUsingRightFinger)
                        //{
                        //    Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.3f, 0.4f, .5f);
                        //}
                        //else
                        //{
                        //    Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.3f, 0.4f, .5f);
                        //}
                    }
                    OnClicked();
                }
                //else if (isClicked && buttonPressDepth <= buttonReleaseDepth)
                else if (isClicked && deepestPressPercentage <= buttonReleaseDepthPercentage)
                {
                    //if (UseHaptics && isUsingFinger)
                    if (UseHaptics)
                    {
                        switch (contactSendersToTrackHandType[indexOfDeepest].Int)
                        {
                            case 2: // right hand
                                Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.1f, 0.25f, 0.25f);
                                break;
                            case 1: // left hand
                                Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.1f, 0.25f, 0.25f);
                                break;
                        }
                        //if (isUsingRightFinger)
                        //{
                        //    Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Right, 0.1f, 0.25f, 0.25f);
                        //}
                        //else
                        //{
                        //    Networking.LocalPlayer.PlayHapticEventInHand(VRC_Pickup.PickupHand.Left, 0.1f, 0.25f, 0.25f);
                        //}

                    }
                    OnUnclicked();
                }

                float buttonPressDepth = contactReceiver.size.z * deepestPressPercentage;
                clickableButton.transform.localPosition = buttonLocalFrontDirection * -buttonPressDepth;

                SendCustomEventDelayedFrames(nameof(_TrackContactSenderLoop), 1);
            }
            else
            {
                clickableButton.transform.localPosition = Vector3.zero;
                isTrackingContact = false;
            }
        }

        private void EnableButton(bool value)
        {
            UpdateColliderOrContactActive();

            if (value)
            {
                if(buttonRenderer == null)
                {
                    Debug.LogError($"buttonRenderer is null");
                }
                if (enabledMaterialPropertyBlock == null)
                {
                    Debug.LogError($"enabledMaterialPropertyBlock is null");
                }
                buttonRenderer.SetPropertyBlock(enabledMaterialPropertyBlock, buttonHighlightMaterialIndex);
            }
            else
            {
                clickableButton.transform.localPosition = Vector3.zero;
                isPressIgnored = false;
                //contactSendersToTrack = null;
                contactSendersToTrack.Clear();
                contactSendersToTrackHandType.Clear();
                buttonRenderer.SetPropertyBlock(null, buttonHighlightMaterialIndex);

                contactReceiver.enabled = false;

                interactableCollider.enabled = false;
            }
        }

        private void UpdateColliderOrContactActive()
        {
            contactReceiver.enabled = isUsingContact && Interactable;

            interactableCollider.enabled = !isUsingContact && !isPlayingClickAnimation && Interactable;
            if (interactableCollider.enabled)
            {
                buttonAnimator.enabled = true;
            }
            else if(!isPlayingClickAnimation)
            {
                buttonAnimator.enabled = false;
            }
        }

        private void OnClicked()
        {
            isClicked = true;
            buttonRenderer.SetPropertyBlock(pressedMaterialPropertyBlock, buttonHighlightMaterialIndex);
            InvokeListeners(onClickEventReceivers, onClickEventReceiverMethodNames);
        }

        private void OnUnclicked()
        {
            isClicked = false;
            lastReleaseTime = Time.timeSinceLevelLoadAsDouble;
            InvokeListeners(onUnclickEventReceivers, onUnclickEventReceiverMethodNames);

            if (Interactable)
            {
                buttonRenderer.SetPropertyBlock(enabledMaterialPropertyBlock, buttonHighlightMaterialIndex);
            }
            else
            {
                EnableButton(false);
            }
        }

        /// <summary>
        /// Internal: called by an animation event in the ButtonClick animation when the button reaches the bottom of its travel. Fires click listeners. Do not call.
        /// </summary>
        public void _OnClickedAnimationEvent()
        {
            OnClicked();
        }

        /// <summary>
        /// Internal: called by an animation event in the ButtonClick animation when the button pops back up. Fires release listeners. Do not call.
        /// </summary>
        public void _OnUnClickedAnimationEvent()
        {
            OnUnclicked();
        }

        /// <summary>
        /// Internal: called by an animation event at the end of the ButtonClick animation. Turns the Interact collider back on so the button can be used again. Do not call.
        /// </summary>
        public void _OnAnimationEndedAnimationEvent()
        {
            isPlayingClickAnimation = false;
            UpdateColliderOrContactActive();
        }

        /// <summary>
        /// VRChat event (desktop or non-contact press): plays the click animation. The collider stays off until the animation ends,
        /// so the button can't be pressed again partway through. Do not call.
        /// </summary>
        public override void Interact()
        {
            isPlayingClickAnimation = true;
            interactableCollider.enabled = false;
            buttonAnimator.SetTrigger("Interact");
        }

        /// <summary>
        /// VRChat event: starts tracking a new local-player sender that entered from the front of the button, and starts the
        /// tracking loop if it isn't already running. Senders from other players, or ones entering from behind, are ignored. Do not call.
        /// </summary>
        public override void OnContactEnter(ContactEnterInfo contactInfo)
        {
            if (!isInVR) return; // The contact receiver is only meant for VR players, so ignore contact events otherwise

            //if (!isTrackingContact && Interactable && isUsingContact)
            if (Interactable && isUsingContact)
            {
                ContactSenderProxy contactSender = contactInfo.contactSender;
                if (contactSender.isValid && contactSender.player != null && contactSender.player.isLocal && !contactSendersToTrack.Contains(new DataToken(contactSender)))
                {
                    //determin if the contact is coming from the front or back of the button; if it is coming from behind, disregard it
                    Vector3 heading = contactSender.position - transform.position;
                    Vector3 worldAxisDirection = transform.TransformDirection(buttonLocalFrontDirection);
                    float signedDistance = Vector3.Dot(heading, worldAxisDirection);
                    if (signedDistance < 0) return; // Contact is coming from behind the button, disregard it

                    //contactSendersToTrack = contactSender;
                    contactSendersToTrack.Add(new DataToken(contactSender));
                    string[] matchingTags = contactInfo.matchingTags;
                    //isUsingFinger = Array.IndexOf(contactInfo.matchingTags, "Finger") >= 0;
                    if (Array.IndexOf(contactInfo.matchingTags, "Finger") >= 0 || Array.IndexOf(contactInfo.matchingTags, "Hand") >= 0)
                    {
                        //isUsingRightFinger = Array.IndexOf(contactInfo.matchingTags, "FingerR") >= 0;
                        if (Array.IndexOf(contactInfo.matchingTags, "FingerR") >= 0 || Array.IndexOf(contactInfo.matchingTags, "HandR") >= 0)
                        {
                            contactSendersToTrackHandType.Add(2);
                        }
                        else
                        {
                            contactSendersToTrackHandType.Add(1);
                        }
                    }
                    else
                    {
                        contactSendersToTrackHandType.Add(0);
                    }

                    if (!isTrackingContact)
                    {
                        isTrackingContact = true;
                        _TrackContactSenderLoop();
                    }                    
                }
            }
        }
        /// <summary>
        /// VRChat event: stops tracking the sender that left. When the last tracked sender leaves, the button releases (if it was
        /// clicked) and ButtonClickable snaps back to its rest position. Do not call.
        /// </summary>
        public override void OnContactExit(ContactExitInfo contactInfo)
        {
            if (!isInVR) return; // The contact receiver is only meant for VR players, so ignore contact events otherwise

            int indexOf = contactSendersToTrack.IndexOf(new DataToken(contactInfo.contactSender));
            if (indexOf != -1)
            {
                contactSendersToTrack.RemoveAt(indexOf);
                contactSendersToTrackHandType.RemoveAt(indexOf);
                if (contactSendersToTrack.Count == 0)
                {
                    isPressIgnored = false;
                    if (isClicked)
                    {
                        OnUnclicked();
                    }
                    clickableButton.transform.localPosition = Vector3.zero;
                }
            }

            ////if (contactInfo.contactSender == contactSendersToTrack)
            //if (contactSendersToTrack.Count == 0)
            //{
            //    if (isClicked)
            //    {
            //        OnUnclicked();
            //    }
            //    clickableButton.transform.localPosition = Vector3.zero;
            //    //contactSendersToTrack = null;
            //}
        }

        
    }
}
