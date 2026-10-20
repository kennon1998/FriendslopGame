using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.Netcode;

namespace Friendslop.UI
{
    public class UpgradeSelectUI : MonoBehaviour
    {
        [Header("Panel")]
        public GameObject upgradePanel;
        public TextMeshProUGUI titleText;

        [Header("Upgrade Cards (assign 3)")]
        public UpgradeCard[] cards = new UpgradeCard[3];

        [Header("References")]
        public Game.UpgradeSystem upgradeSystem;

        private int[] currentChoices;
        private bool isSelectingPlayer = false;

        [System.Serializable]
        public class UpgradeCard
        {
            public GameObject cardObject;
            public TextMeshProUGUI nameText;
            public TextMeshProUGUI descriptionText;
            public TextMeshProUGUI levelText;
            public Button selectButton;
            public Image iconImage;
            public Image backgroundImage;
        }

        private void Start()
        {
            if (upgradePanel != null)
                upgradePanel.SetActive(false);

            for (int i = 0; i < cards.Length; i++)
            {
                int index = i;
                if (cards[i].selectButton != null)
                {
                    cards[i].selectButton.onClick.AddListener(() => OnUpgradeSelected(index));
                }
            }
        }

        public void ShowUpgradeSelection(int[] upgradeIndices)
        {
            if (upgradePanel == null || upgradeSystem == null) return;

            currentChoices = upgradeIndices;
            isSelectingPlayer = true;
            upgradePanel.SetActive(true);

            if (titleText != null)
                titleText.text = "CHOOSE YOUR UPGRADE";

            for (int i = 0; i < cards.Length; i++)
            {
                if (i < upgradeIndices.Length)
                {
                    var upgrade = upgradeSystem.allUpgrades[upgradeIndices[i]];
                    var card = cards[i];

                    card.cardObject.SetActive(true);

                    if (card.nameText != null)
                        card.nameText.text = upgrade.upgradeName;
                    if (card.descriptionText != null)
                        card.descriptionText.text = upgrade.description;

                    ulong localId = NetworkManager.Singleton.LocalClientId;
                    int currentLevel = upgradeSystem.GetUpgradeLevel(localId, upgrade.type);
                    if (card.levelText != null)
                    {
                        if (currentLevel > 0)
                            card.levelText.text = $"Level {currentLevel} > {currentLevel + 1}";
                        else
                            card.levelText.text = "NEW!";
                    }

                    if (card.backgroundImage != null)
                    {
                        card.backgroundImage.color = GetCategoryColor(upgrade.type);
                    }
                }
                else
                {
                    cards[i].cardObject.SetActive(false);
                }
            }
        }

        private void OnUpgradeSelected(int cardIndex)
        {
            if (!isSelectingPlayer || currentChoices == null) return;
            if (cardIndex >= currentChoices.Length) return;

            int upgradeIndex = currentChoices[cardIndex];
            upgradeSystem.SelectUpgradeServerRpc(upgradeIndex);

            isSelectingPlayer = false;
            upgradePanel.SetActive(false);
        }

        private Color GetCategoryColor(Game.UpgradeType type)
        {
            return type switch
            {
                Game.UpgradeType.MiningSpeed or
                Game.UpgradeType.MiningRadius or
                Game.UpgradeType.MiningRange or
                Game.UpgradeType.InstantMine
                    => new Color(0.9f, 0.7f, 0.2f, 0.3f),

                Game.UpgradeType.MoveSpeed or
                Game.UpgradeType.JumpHeight or
                Game.UpgradeType.DoubleJump or
                Game.UpgradeType.DashAbility
                    => new Color(0.3f, 0.5f, 0.9f, 0.3f),

                Game.UpgradeType.BlockRegen or
                Game.UpgradeType.Earthquake or
                Game.UpgradeType.Slippery or
                Game.UpgradeType.BigShovel or
                Game.UpgradeType.TinyTerror
                    => new Color(0.7f, 0.3f, 0.9f, 0.3f),

                Game.UpgradeType.WeakenBlocks or
                Game.UpgradeType.KnockbackDig or
                Game.UpgradeType.ThrowDirt
                    => new Color(0.9f, 0.3f, 0.3f, 0.3f),

                _ => new Color(0.5f, 0.5f, 0.5f, 0.3f),
            };
        }

        public void Hide()
        {
            isSelectingPlayer = false;
            if (upgradePanel != null)
                upgradePanel.SetActive(false);
        }
    }
}
