using System.Collections;
using System.Collections.Generic;
using UnityEngine;
namespace Vincil.VUSharp.UI.ContactButton
{
    /// <summary>
    /// A physical 3D push button. VR players press it with their hands or fingers through a box-shaped
    /// VRC Contact Receiver, and the clickable part of the button moves in to follow their finger. Players not
    /// in VR, or every player when <see cref="ContactButton.UseContact"/> is off, press it with the
    /// standard "Interact" collider, which plays a click animation instead.
    /// <para>
    /// Expected setup (provided by the ContactButton prefabs): on this GameObject, a VRCContactReceiver with a
    /// Box shape, a Collider and an Animator. A child named "ButtonClickable" with a Renderer, one of whose
    /// materials is named "ButtonHighlight". The button presses along its local +Z axis, and its front faces local -Z.
    /// </para>
    /// </summary>
    public abstract class Contact3DButton : ContactButton
    {
        [Tooltip("The emissive color of the button's highlight while the button is enabled and not pressed. Read once, the first time it is used; changes after that are ignored.")]
        [ColorUsage(false, false)]
        [SerializeField] protected Color enabledEmissiveColor = Color.white;
        [Tooltip("The emissive color of the button's highlight while the button is pressed. Read once, the first time it is used; changes after that are ignored.")]
        [ColorUsage(false, false)]
        [SerializeField] protected Color pressedEmissiveColor = Color.green;
    }
}
