
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.Dynamics;
using VRC.SDK3.Data;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;
using VRC.Udon;

namespace Vincil.VUSharp.UI.ContactButton
{
    /// <summary>
    /// Concrete <see cref="ContactUISlider"/>. Don't reference this type directly; use <see cref="ContactUISlider"/>.
    /// <para>
    /// Contact mode (VR + <see cref="ContactUIElement.UseContact"/>): the box receiver covers the slider's rect and is
    /// <see cref="ContactUISlider.contactDepth"/> meters deep, centered on its face (see <see cref="_UpdateContactSize"/>).
    /// The first local-player sender to enter from the front presses the slider. While pressed, the oldest sender still in
    /// contact is projected onto the slider's handle (or fill) area every frame, the same mapping Unity uses for a pointer
    /// drag, and the result is written to the UI Slider. The slider releases when the last sender leaves.
    /// </para>
    /// <para>
    /// Every value change, contact or pointer, goes through the UI Slider's On Value Changed event, which calls
    /// <see cref="_OnUISliderValueChanged"/>. That is the only place value-changed listeners are fired.
    /// </para>
    /// <para>
    /// Every time the slider is enabled, contacts are blocked for 0.5 seconds. This stops a hand that is already over the
    /// slider when a menu opens from pressing it straight away.
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    internal class ContactUISliderImplementation : ContactUISlider
    {
        Slider _uiSlider;
        Slider uiSlider
        {
            get
            {
                if (_uiSlider == null)
                {
                    _uiSlider = GetComponent<Slider>();
                    if (_uiSlider == null)
                    {
                        Debug.LogError($"[ContactButton] Couldn't find a UI Slider!", gameObject);
                    }
                }
                return _uiSlider;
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
                        Debug.LogError($"[ContactButton] Couldn't find a Contact Receiver!", gameObject);
                    }
                }
                return _contactReceiver;
            }
        }

        DataList onValueChangedEventReceivers = new DataList();
        DataList onValueChangedEventReceiverMethodNames = new DataList();

        DataList onPressEventReceivers = new DataList();
        DataList onPressEventReceiverMethodNames = new DataList();

        DataList onReleaseEventReceivers = new DataList();
        DataList onReleaseEventReceiverMethodNames = new DataList();

        // Local-player contact senders currently touching the slider (ContactSenderProxy references), oldest first, and the
        // hand each one belongs to (HAND_* constants) at the same index. The oldest sender drives the value.
        DataList contactSendersInContact = new DataList();
        DataList contactSenderHands = new DataList();

        bool isPressed = false;
        bool isTrackingLoopRunning = false; // true while a _TrackContactLoop call is scheduled

        bool isInVR = false;
        bool isUsingContact = false;

        // OnEnable cooldown state: while isContactDisabledInternally is true, the receiver is kept off even if the slider is interactable.
        bool isContactDisabledInternally = false;
        double timeToEnableContact = 0; // Time.timeSinceLevelLoad at which the cooldown ends; pushed back if the slider is re-enabled during the cooldown
        bool isInOnEnableCooldown = false; // true while a _EndEnabledContactCooldown call is scheduled

        readonly Vector3 sliderLocalFrontDirection = Vector3.back; // Local direction the slider's face points (toward the player); used to reject contacts that enter from behind

        // The UI Slider's original normal and disabled colors. In contact mode, the slider is set to non-interactable and its
        // disabledColor is swapped between these and pressedColor to fake the normal and pressed looks.
        Color sliderBaseColor;
        Color sliderDisabledColor;

        float lastHapticStepValue; // Value at the last whole-number step tick, so ticks play once per step while dragging

        void Start()
        {
            isInVR = Networking.LocalPlayer.IsUserInVR();

            sliderBaseColor = uiSlider.colors.normalColor;
            sliderDisabledColor = uiSlider.colors.disabledColor;

            InitializeInspectorListeners();

            isUsingContact = UseContact && isInVR;
            SetInteractable(Interactable);
        }

        private void OnEnable()
        {
            isContactDisabledInternally = true;
            contactReceiver.enabled = false;
            timeToEnableContact = Time.timeSinceLevelLoadAsDouble + .5;
            if (!isInOnEnableCooldown)
            {
                isInOnEnableCooldown = true;
                SendCustomEventDelayedSeconds(nameof(_EndEnabledContactCooldown), .5f);
            }

            if (!hasDelayUpdateContactSizeQueued)
            {
                hasDelayUpdateContactSizeQueued = true;
                SendCustomEventDelayedFrames(nameof(_DelayUpdateContactSize), 2);
            }
        }

        private void OnDisable()
        {
            if (isPressed)
            {
                OnReleased();
            }
            ClearContactSenders();
        }

        bool hasDelayUpdateContactSizeQueued = false;
        /// <summary>
        /// Internal: scheduled two frames after OnEnable so that the canvas layout has settled before <see cref="_UpdateContactSize"/>
        /// measures the slider. Only public so that <c>SendCustomEventDelayedFrames</c> can call it; do not call.
        /// </summary>
        public void _DelayUpdateContactSize()
        {
            _UpdateContactSize();
            hasDelayUpdateContactSizeQueued = false;
        }

        /// <summary>
        /// Internal: ends the OnEnable contact cooldown, or reschedules itself if the slider was re-enabled and the cooldown was
        /// extended. Only public so that <c>SendCustomEventDelayedSeconds</c> can call it; do not call.
        /// </summary>
        public void _EndEnabledContactCooldown()
        {
            if (Time.timeSinceLevelLoadAsDouble >= timeToEnableContact)
            {
                isContactDisabledInternally = false;
                SetInteractable(Interactable); // re-enables only when interactable; a slider disabled while hidden stays disabled
                isInOnEnableCooldown = false;
            }
            else
            {
                SendCustomEventDelayedSeconds(nameof(_EndEnabledContactCooldown), (float)(timeToEnableContact - Time.timeSinceLevelLoadAsDouble));
            }
        }

        bool areInspectorListenersInitialized = false;
        /// <summary>
        /// Copies the listeners assigned in the inspector into the runtime lists, once. Called from Start and from every
        /// Add/Remove method, so that listeners added or removed by other scripts before this slider's Start still interact
        /// correctly with the inspector ones.
        /// </summary>
        private void InitializeInspectorListeners()
        {
            if (areInspectorListenersInitialized) return;
            areInspectorListenersInitialized = true;

            if (onValueChangedEventReceiversArray != null)
            {
                for (int i = 0; i < onValueChangedEventReceiversArray.Length; i++)
                {
                    AddListener(onValueChangedEventReceivers, onValueChangedEventReceiverMethodNames, onValueChangedEventReceiversArray[i], onValueChangedEventReceiverMethodNamesArray[i], "OnValueChanged");
                }
            }

            if (onPressEventReceiversArray != null)
            {
                for (int i = 0; i < onPressEventReceiversArray.Length; i++)
                {
                    AddListener(onPressEventReceivers, onPressEventReceiverMethodNames, onPressEventReceiversArray[i], onPressEventReceiverMethodNamesArray[i], "OnPress");
                }
            }

            if (onReleaseEventReceiversArray != null)
            {
                for (int i = 0; i < onReleaseEventReceiversArray.Length; i++)
                {
                    AddListener(onReleaseEventReceivers, onReleaseEventReceiverMethodNames, onReleaseEventReceiversArray[i], onReleaseEventReceiverMethodNamesArray[i], "OnRelease");
                }
            }
        }

        #region Listener registration

        public override void AddOnValueChangedListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onValueChangedEventReceivers, onValueChangedEventReceiverMethodNames, udonSharpBehaviour, MethodToCallName, "OnValueChanged");
        }

        public override void AddOnValueChangedListener(UdonBehaviour udonBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onValueChangedEventReceivers, onValueChangedEventReceiverMethodNames, udonBehaviour, MethodToCallName, "OnValueChanged");
        }

        public override void AddOnPressListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onPressEventReceivers, onPressEventReceiverMethodNames, udonSharpBehaviour, MethodToCallName, "OnPress");
        }

        public override void AddOnPressListener(UdonBehaviour udonBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onPressEventReceivers, onPressEventReceiverMethodNames, udonBehaviour, MethodToCallName, "OnPress");
        }

        public override void AddOnReleaseListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onReleaseEventReceivers, onReleaseEventReceiverMethodNames, udonSharpBehaviour, MethodToCallName, "OnRelease");
        }

        public override void AddOnReleaseListener(UdonBehaviour udonBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            AddListener(onReleaseEventReceivers, onReleaseEventReceiverMethodNames, udonBehaviour, MethodToCallName, "OnRelease");
        }

        public override bool RemoveOnValueChangedListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onValueChangedEventReceivers, onValueChangedEventReceiverMethodNames, udonSharpBehaviour, MethodToCallName);
        }

        public override bool RemoveOnValueChangedListener(UdonBehaviour udonBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onValueChangedEventReceivers, onValueChangedEventReceiverMethodNames, udonBehaviour, MethodToCallName);
        }

        public override bool RemoveOnPressListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onPressEventReceivers, onPressEventReceiverMethodNames, udonSharpBehaviour, MethodToCallName);
        }

        public override bool RemoveOnPressListener(UdonBehaviour udonBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onPressEventReceivers, onPressEventReceiverMethodNames, udonBehaviour, MethodToCallName);
        }

        public override bool RemoveOnReleaseListener(UdonSharpBehaviour udonSharpBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onReleaseEventReceivers, onReleaseEventReceiverMethodNames, udonSharpBehaviour, MethodToCallName);
        }

        public override bool RemoveOnReleaseListener(UdonBehaviour udonBehaviour, string MethodToCallName)
        {
            InitializeInspectorListeners();
            return RemoveListener(onReleaseEventReceivers, onReleaseEventReceiverMethodNames, udonBehaviour, MethodToCallName);
        }

        #endregion

        #region Value access

        protected override float GetSliderValue()
        {
            return uiSlider.value;
        }

        protected override void SetSliderValue(float value)
        {
            uiSlider.value = value; // fires On Value Changed -> _OnUISliderValueChanged
        }

        protected override float GetSliderNormalizedValue()
        {
            return uiSlider.normalizedValue;
        }

        protected override void SetSliderNormalizedValue(float value)
        {
            uiSlider.normalizedValue = value;
        }

        protected override bool GetIsPressed()
        {
            return isPressed;
        }

        public override void SetValueWithoutNotify(float value)
        {
            uiSlider.SetValueWithoutNotify(value);
            lastHapticStepValue = uiSlider.value;
        }

        #endregion

        public override void _UpdateContactSize()
        {
            RectTransform rectTransform = GetComponent<RectTransform>();
            if (rectTransform == null)
            {
                Debug.LogError("[ContactButton] UI contact slider isn't attached to a RectTransform and cannot resize itself properly!", gameObject);
                return;
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(rectTransform);

            Vector3[] corners = new Vector3[4];
            rectTransform.GetWorldCorners(corners);

            float worldWidth = Vector3.Distance(corners[0], corners[3]);
            float worldHeight = Vector3.Distance(corners[0], corners[1]);

            Vector3 lossyScale = transform.lossyScale;
            float depthScale = Mathf.Abs(lossyScale.z) > 1e-6f ? Mathf.Abs(lossyScale.z) : Mathf.Abs(lossyScale.x); // world canvases sometimes leave z unscaled or zero

            float xSize = worldWidth / Mathf.Abs(lossyScale.x);
            float ySize = worldHeight / Mathf.Abs(lossyScale.y);
            float zSize = contactDepth / depthScale;

            // Center the box on the rect, which isn't the pivot when the pivot is off-center
            Rect rect = rectTransform.rect;
            contactReceiver.position = new Vector3(rect.center.x, rect.center.y, 0f);
            contactReceiver.size = new Vector3(xSize, ySize, zSize);
            contactReceiver.ApplyConfigurationChanges();
        }

        protected override void SetInteractable(bool value)
        {
            if (!isPressed)
            {
                EnableSlider(value);
            }
        }

        protected override void SetIsUsingContact(bool value)
        {
            isUsingContact = value && isInVR;
            if (Interactable)
            {
                UpdateContactOrPointerActive();
            }
        }

        private void EnableSlider(bool value)
        {
            if (value)
            {
                UpdateContactOrPointerActive();
            }
            else
            {
                contactReceiver.enabled = false;
                ClearContactSenders();
                var colors = uiSlider.colors;
                colors.disabledColor = sliderDisabledColor;
                uiSlider.colors = colors;
                uiSlider.interactable = false;
            }
        }

        private void UpdateContactOrPointerActive()
        {
            if (isUsingContact)
            {
                if (!isContactDisabledInternally)
                {
                    contactReceiver.enabled = true;
                }
                var colors = uiSlider.colors;
                colors.disabledColor = isPressed ? colors.pressedColor : sliderBaseColor;
                uiSlider.colors = colors;
                uiSlider.interactable = false;
            }
            else
            {
                contactReceiver.enabled = false;
                var colors = uiSlider.colors;
                colors.disabledColor = sliderDisabledColor;
                uiSlider.colors = colors;
                uiSlider.interactable = true;
            }
        }

        private void ClearContactSenders()
        {
            contactSendersInContact.Clear();
            contactSenderHands.Clear();
        }

        private void OnPressed()
        {
            isPressed = true;
            lastHapticStepValue = uiSlider.value;
            if (isUsingContact)
            {
                var colors = uiSlider.colors;
                colors.disabledColor = colors.pressedColor;
                uiSlider.colors = colors;
            }
            InvokeListeners(onPressEventReceivers, onPressEventReceiverMethodNames);

            UpdateValueFromTrackedContact();
            if (!isTrackingLoopRunning)
            {
                isTrackingLoopRunning = true;
                SendCustomEventDelayedFrames(nameof(_TrackContactLoop), 1);
            }
        }

        private void OnReleased()
        {
            isPressed = false;
            var colors = uiSlider.colors;
            colors.disabledColor = isUsingContact ? sliderBaseColor : sliderDisabledColor;
            uiSlider.colors = colors;
            InvokeListeners(onReleaseEventReceivers, onReleaseEventReceiverMethodNames);

            if (!Interactable)
            {
                EnableSlider(false);
            }
        }

        /// <summary>
        /// Internal: runs once per frame while the slider is pressed and moves the value to follow the tracked contact.
        /// Only public so that <c>SendCustomEventDelayedFrames</c> can call it; do not call.
        /// </summary>
        public void _TrackContactLoop()
        {
            if (!isPressed || contactSendersInContact.Count == 0)
            {
                isTrackingLoopRunning = false;
                return;
            }
            UpdateValueFromTrackedContact();
            SendCustomEventDelayedFrames(nameof(_TrackContactLoop), 1);
        }

        /// <summary>
        /// Projects the oldest valid sender onto the slider's handle (or fill) area and writes the result to the UI Slider,
        /// using the same mapping as Unity's pointer drag. Invalid senders (left the world, avatar changed) are dropped and
        /// the slider is released if none remain.
        /// </summary>
        private void UpdateValueFromTrackedContact()
        {
            while (contactSendersInContact.Count > 0)
            {
                ContactSenderProxy sender = (ContactSenderProxy)contactSendersInContact[0].Reference;
                if (sender.isValid)
                {
                    if (TryGetNormalizedValueAt(sender.position, out float normalized))
                    {
                        uiSlider.normalizedValue = normalized; // fires On Value Changed only if the value actually changed
                    }
                    return;
                }
                contactSendersInContact.RemoveAt(0);
                contactSenderHands.RemoveAt(0);
            }

            if (isPressed)
            {
                OnReleased();
            }
        }

        /// <summary>
        /// Gets the 0 to 1 slider position under a world point.
        /// </summary>
        /// <returns>False if the slider has no usable drag area; <paramref name="normalized"/> is then 0.</returns>
        private bool TryGetNormalizedValueAt(Vector3 worldPosition, out float normalized)
        {
            normalized = 0f;
            RectTransform dragArea = GetDragArea();
            if (dragArea == null) return false;

            Rect rect = dragArea.rect;
            Vector3 localPoint = dragArea.InverseTransformPoint(worldPosition);

            Slider.Direction direction = uiSlider.direction;
            bool isHorizontal = direction == Slider.Direction.LeftToRight || direction == Slider.Direction.RightToLeft;
            bool isReversed = direction == Slider.Direction.RightToLeft || direction == Slider.Direction.TopToBottom;

            float length = isHorizontal ? rect.width : rect.height;
            if (length <= 0f) return false;
            float offset = isHorizontal ? localPoint.x - rect.xMin : localPoint.y - rect.yMin;

            float fraction = Mathf.Clamp01(offset / length);
            normalized = isReversed ? 1f - fraction : fraction;
            return true;
        }

        /// <summary>
        /// The rect Unity's Slider maps a pointer into: the handle's parent (Handle Slide Area), else the fill's parent
        /// (Fill Area), else the slider itself.
        /// </summary>
        private RectTransform GetDragArea()
        {
            RectTransform handleRect = uiSlider.handleRect;
            if (handleRect != null && handleRect.parent != null)
            {
                return handleRect.parent.GetComponent<RectTransform>();
            }
            RectTransform fillRect = uiSlider.fillRect;
            if (fillRect != null && fillRect.parent != null)
            {
                return fillRect.parent.GetComponent<RectTransform>();
            }
            return GetComponent<RectTransform>();
        }

        /// <summary>
        /// Internal: wired to the UI Slider's On Value Changed. Fires value-changed listeners for every change, contact or
        /// pointer, and plays a light step tick while pressed with Whole Numbers on. Do not call.
        /// </summary>
        public void _OnUISliderValueChanged()
        {
            if (isPressed && uiSlider.wholeNumbers && contactSenderHands.Count > 0 && uiSlider.value != lastHapticStepValue)
            {
                lastHapticStepValue = uiSlider.value;
                PlayHapticsInHand(contactSenderHands[0].Int, 0.03f, 0.2f, .5f);
            }
            InvokeListeners(onValueChangedEventReceivers, onValueChangedEventReceiverMethodNames);
        }

        /// <summary>
        /// VRChat event: records a local-player sender that touched the slider from the front. If the slider isn't already
        /// pressed, it plays haptics, fires press listeners and starts following the sender. Senders from other players, or ones
        /// entering from behind, are ignored. Do not call.
        /// </summary>
        public override void OnContactEnter(ContactEnterInfo contactInfo)
        {
            if (!isInVR) return; // The contact receiver is only meant for VR players, so ignore contact events otherwise
            if (!Interactable || !isUsingContact) return;

            ContactSenderProxy contactSender = contactInfo.contactSender;
            if (!contactSender.isValid || contactSender.player == null || !contactSender.player.isLocal) return;
            if (contactSendersInContact.Contains(new DataToken(contactSender))) return;

            // Determine if the contact is coming from the front or back of the slider; if it is coming from behind, disregard it
            Vector3 heading = contactSender.position - transform.position;
            Vector3 worldFrontDirection = transform.TransformDirection(sliderLocalFrontDirection);
            if (Vector3.Dot(heading, worldFrontDirection) < 0) return;

            int hand = GetHandFromContactTags(contactInfo.matchingTags);
            contactSendersInContact.Add(new DataToken(contactSender));
            contactSenderHands.Add(hand);

            if (!isPressed)
            {
                PlayHapticsInHand(hand, 0.3f, 0.4f, .5f);
                OnPressed();
            }
        }

        /// <summary>
        /// VRChat event: removes the sender that left. If another sender is still touching, it takes over driving the value.
        /// When the last one leaves while the slider is pressed, it plays haptics and fires release listeners. Do not call.
        /// </summary>
        public override void OnContactExit(ContactExitInfo contactInfo)
        {
            if (!isInVR) return; // The contact receiver is only meant for VR players, so ignore contact events otherwise

            int index = contactSendersInContact.IndexOf(new DataToken(contactInfo.contactSender));
            if (index == -1) return;

            int hand = contactSenderHands[index].Int;
            contactSendersInContact.RemoveAt(index);
            contactSenderHands.RemoveAt(index);

            if (contactSendersInContact.Count == 0 && isPressed)
            {
                PlayHapticsInHand(hand, 0.1f, 0.25f, 0.25f);
                OnReleased();
            }
        }
    }
}
