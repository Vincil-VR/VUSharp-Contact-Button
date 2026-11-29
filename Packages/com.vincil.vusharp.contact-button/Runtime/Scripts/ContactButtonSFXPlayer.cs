using System.Collections;
using System.Collections.Generic;
using UdonSharp;
using UnityEngine;

namespace Vincil.VUSharp.UI.ContactButton
{
    /// <summary>
    /// Plays a sound when a contact button is pressed and released. Put it on a GameObject that has an AudioSource, then add
    /// <c>_OnButtonClicked</c> as one of the button's OnClick listeners and <c>_OnButtonUnclicked</c> as one of its OnRelease listeners
    /// (the "ContactButton (With Audio)" prefab is already set up this way). Sounds play locally through <c>PlayOneShot</c>, so
    /// overlapping presses don't cut each other off.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    internal class ContactButtonSFXPlayer : UdonSharpBehaviour
    {
        [Tooltip("Sound played when the button is pressed. Leave empty for no sound.")]
        [SerializeField] AudioClip clickSFX;
        [Tooltip("Sound played when the button is released. Leave empty for no sound.")]
        [SerializeField] AudioClip unclickSFX;
        AudioSource audioSource;

        private void Start()
        {
            audioSource = GetComponent<AudioSource>();
        }

        /// <summary>
        /// Button listener: plays <see cref="clickSFX"/>. Register it as an OnClick listener.
        /// </summary>
        public void _OnButtonClicked()
        {
            if (audioSource != null && clickSFX != null)
            {
                audioSource.PlayOneShot(clickSFX);
            }
        }

        /// <summary>
        /// Button listener: plays <see cref="unclickSFX"/>. Register it as an OnRelease listener.
        /// </summary>
        public void _OnButtonUnclicked()
        {
            if (audioSource != null && unclickSFX != null)
            {
                audioSource.PlayOneShot(unclickSFX);
            }
        }
    }
}
