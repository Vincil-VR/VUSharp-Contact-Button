using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Data;
using VRC.SDKBase;

namespace Vincil.VUSharp.UI.ContactButton.Example
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class DemoButtonManager : UdonSharpBehaviour
    {
        [SerializeField] TextMeshProUGUI toggleUsingContactsUIField;

        private bool isUsingContacts = true;

        private DataList managedButtons = new DataList();
        private DataList managedCanvasColliders = new DataList();

        // Accepts any contact element (buttons and sliders) through their shared ContactUIElement base class
        public void AddButtonsToManager(ContactUIElement[] contactElements)
        {
            foreach (ContactUIElement element in contactElements)
            {
                managedButtons.Add(element);
            }
        }

        public void AddButtonToManager(ContactUIElement contactElement)
        {
            managedButtons.Add(contactElement);
        }

        public void AddCanvasColliderToManager(Collider canvasCollider)
        {
            managedCanvasColliders.Add(canvasCollider);
        }

        public void _OnToggleUsingContactsButtonClicked()
        {
            isUsingContacts = !isUsingContacts;
            for (int i = managedButtons.Count - 1; i >= 0; i--)
            {
                ContactUIElement element = (ContactUIElement)managedButtons[i].Reference;
                if(element != null)
                {
                    element.UseContact = isUsingContacts;
                }
                else
                {
                    managedButtons.RemoveAt(i);
                }
            }
            for (int i = managedCanvasColliders.Count - 1; i >= 0; i--)
            {
                Collider collider = (Collider)managedCanvasColliders[i].Reference;
                if (collider != null)
                {
                    collider.enabled = !Networking.LocalPlayer.IsUserInVR() || !isUsingContacts;
                }
                else
                {
                    managedCanvasColliders.RemoveAt(i);
                }
            }
            toggleUsingContactsUIField.text = isUsingContacts ? "Stop Using Contacts" : "Start Using Contacts";
        }
    }
}
