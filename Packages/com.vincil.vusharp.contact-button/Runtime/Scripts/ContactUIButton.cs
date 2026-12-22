using System.Collections;
using System.Collections.Generic;
using UdonSharp;
using UnityEngine;
using VRC.Udon;

namespace Vincil.VUSharp.UI.ContactButton
{
    /// <summary>
    /// Adds contact (touch) input to a Unity UI Button on a world-space canvas. VR players press it by touching the
    /// button's face with a hand or finger. It clicks as soon as contact is made and releases once every contact has left.
    /// Players not in VR, or every player when <see cref="ContactButton.UseContact"/> is off, use the
    /// regular UI Button with the VRChat pointer.
    /// <para>
    /// Expected setup (provided by the Contact UI Button prefab): on this GameObject, a RectTransform, a UI Button whose
    /// OnClick calls this behaviour's <c>_OnUIButtonClicked</c> event, and a box-shaped VRCContactReceiver. While contacts are
    /// active, the UI Button is set to non-interactable and its disabled color shows the normal and pressed tints.
    /// </para>
    /// <para>
    /// A UI pointer click fires click listeners only. Release listeners fire only for contact presses.
    /// </para>
    /// </summary>
    public abstract class ContactUIButton : ContactButton
    {
        [Tooltip("How far, in meters, the touch area extends behind the button's face. It keeps a finger that pushes through the button in contact, so the next finger doesn't click it again. Contacts that enter from behind the face are still ignored.")]
        [SerializeField, Min(0f)] protected float contactDepthBehind = 0.1f;

        /// <summary>
        /// Resizes the contact receiver to match the button's current RectTransform size in world space.
        /// This runs automatically two frames after the button is enabled. Call it yourself after changing the button's
        /// size, its layout, or the canvas scale while the button stays enabled. It forces an immediate layout rebuild,
        /// so avoid calling it every frame.
        /// </summary>
        public abstract void _UpdateContactSize();
    }
}
