using System;
using System.Collections.Generic;
using System.Linq;
using MortalGame.Editor;
using MortalGame.GameData;
using MortalGame.GameModel;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MortalGame.Tests
{
    public class GameContentIntegrityValidationTests
    {
        [Test]
        public void ValidateNestedContent_PreservesIssueTypeContextAndInvalidEnumValue()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();
            try
            {
                card.Data.ID = "invalid-damage-diagnostic";
                card.Data.Effects.Add(new DamageEffect
                {
                    Type = (DamageType)999,
                    Targets = new SingleCharacterCollection(),
                    Value = new ConstInteger { Value = 1 }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var issues = GameDataValidator.ValidateNestedContent(catalog);
                var damageIssue = issues.OfType<ValidationIssue.InvalidDamageType>().Single();

                Assert.That(damageIssue.Type, Is.EqualTo((DamageType)999));
                Assert.That(damageIssue.Context, Does.Contain("CardData"));
                Assert.That(damageIssue.Code, Is.EqualTo(nameof(ValidationIssue.InvalidDamageType)));
                Assert.That(damageIssue.Message, Does.Contain("999"));
                Assert.That(issues.OfType<ValidationIssue.MissingRequiredValue>(), Is.Not.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void IssueDeduplication_PreservesOriginalMessageSemanticsAndFirstIssueData()
        {
            var first = new ValidationIssue.MissingCardData("asset");
            var sameMessage = new ValidationIssue.MissingRequiredValue("asset 的 CardData");
            var issues = new ValidationIssue[] { first, sameMessage, new ValidationIssue.MissingCardData("other") }
                .Distinct(ValidationIssueMessageComparer.Instance).ToArray();

            Assert.That(issues.Length, Is.EqualTo(2));
            Assert.That(issues[0], Is.SameAs(first));
            Assert.That(((ValidationIssue.MissingCardData)issues[0]).Context, Is.EqualTo("asset"));
        }

        [Test]
        public void DefaultCatalog_HasValidNestedContent()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<GameContentCatalog>(
                ProjectAssetPaths.GameContent.Catalog);

            Assert.That(ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog)), Is.Empty);
        }

        [Test]
        public void ValidateNestedContent_ReportsDeepTargetValueAndCollectionNulls()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "invalid-deep-card";
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new SingleCharacterCollection(),
                    Value = null
                });
                card.Data.TriggeredEffects[CardTriggeredTiming.Drawed] = new ConditionalCardEffect[] { null };
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(errors, Has.Some.Contains("Effects[0].Targets.Target 為空"));
                Assert.That(errors, Has.Some.Contains("Effects[0].Value 為空"));
                Assert.That(errors, Has.Some.Contains("TriggeredEffects[Drawed][0] 為空"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_ReportsLifeTimeLevelAndSessionReferenceErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var playerBuff = ScriptableObject.CreateInstance<PlayerBuffDataScriptable>();

            try
            {
                playerBuff.Data.ID = "invalid-session-buff";
                playerBuff.Data.MaxLevel = 0;
                playerBuff.Data.LifeTimeData = null;
                playerBuff.Data.Sessions["boolean-session"] = new SessionBoolean();
                playerBuff.Data.BuffEffects[GameTiming.BeforeTurnEnd] = new[]
                {
                    new ConditionalPlayerBuffEffect
                    {
                        Conditions = new List<ICondition>
                        {
                            new PlayerBuffCondition
                            {
                                PlayerBuff = new TriggeredPlayerBuff(),
                                Conditions = new List<IPlayerBuffValueCondition>
                                {
                                    new PlayerBuffSessionCondition
                                    {
                                        SessionKey = "missing-session",
                                        Conditions = new List<IReactionSessionValueCondition>()
                                    }
                                }
                            }
                        },
                        Effect = new ModifyCardPlayAttributeEffect
                        {
                            Value = new PlayerBuffSessionInteger
                            {
                                PlayerBuff = new TriggeredPlayerBuff(),
                                SessionIntegerId = "boolean-session"
                            }
                        }
                    }
                };
                _SetCatalogArray(catalog, "_playerBuffAssets", playerBuff);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(errors, Has.Some.Contains("LifeTimeData 為空"));
                Assert.That(errors, Has.Some.Contains("MaxLevel 必須大於 0"));
                Assert.That(errors, Has.Some.Contains("引用不存在的 Session：missing-session"));
                Assert.That(errors, Has.Some.Contains("必須引用 SessionInteger：boolean-session"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(playerBuff);
            }
        }

        [Test]
        public void ValidateNestedContent_WithNegativeAddCardBuffConstantLevel_ReportsError()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "negative-add-card-buff-level";
                card.Data.Effects.Add(new AddCardBuffEffect
                {
                    TargetCards = new SingleCardCollection { TargetCard = new TriggeredCard() },
                    AddCardBuffDatas =
                    {
                        new AddCardBuffData
                        {
                            CardBuffId = "test-card-buff",
                            Level = new ConstInteger { Value = -1 }
                        }
                    }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(errors, Has.Some.Contains("AddCardBuffData.Level 不可為負數"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithInvalidExtremumIntegerValues_ReportsErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "invalid-extremum-integer";
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new MinimumInteger()
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new MinimumInteger
                    {
                        Values =
                        {
                            new ConstInteger { Value = 1 },
                            null
                        }
                    }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new MaximumInteger()
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new MaximumInteger
                    {
                        Values =
                        {
                            new ConstInteger { Value = 1 },
                            null
                        }
                    }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(
                    errors,
                    Has.Some.Contains("MinimumInteger.Values 至少需要一項"));
                Assert.That(
                    errors,
                    Has.Some.Contains("Effects[1].Value.Values[1] 為空"));
                Assert.That(
                    errors,
                    Has.Some.Contains("MaximumInteger.Values 至少需要一項"));
                Assert.That(
                    errors,
                    Has.Some.Contains("Effects[3].Value.Values[1] 為空"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithValidTurnParityComposition_ReturnsNoErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "valid-turn-parity";
                card.Data.TransformRules.Add(new CardTransformRule
                {
                    RuleId = "even-turn",
                    TransformKey = "form",
                    Timing = GameTiming.AfterTurnStart,
                    Conditions =
                    {
                        new IntegerCondition
                        {
                            Value = new ArithmeticInteger
                            {
                                Operation = ArithmeticType.Remainder,
                                Left = new TurnCountInteger(),
                                Right = new ConstInteger { Value = 2 }
                            },
                            Conditions =
                            {
                                new IntegerCompare
                                {
                                    Arithmetic = ArithmeticConditionType.Equal,
                                    CompareValue = new ConstInteger { Value = 0 }
                                }
                            }
                        }
                    },
                    Operation = new ApplyCardTransformOperationData
                    {
                        TargetCardDataId = "shield-form"
                    }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(errors, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithInvalidArithmeticInteger_ReportsErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "invalid-arithmetic-integer";
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new ArithmeticInteger
                    {
                        Operation = ArithmeticType.None,
                        Left = new ConstInteger { Value = 1 },
                        Right = new ConstInteger { Value = 1 }
                    }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new ArithmeticInteger
                    {
                        Operation = ArithmeticType.Overwrite,
                        Left = new ConstInteger { Value = 1 },
                        Right = new ConstInteger { Value = 1 }
                    }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new ArithmeticInteger
                    {
                        Operation = ArithmeticType.Remainder,
                        Left = new TurnCountInteger(),
                        Right = new ConstInteger { Value = 0 }
                    }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new ArithmeticInteger
                    {
                        Operation = ArithmeticType.Divide,
                        Left = new TurnCountInteger(),
                        Right = new ConstInteger { Value = 0 }
                    }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new ArithmeticInteger
                    {
                        Operation = ArithmeticType.Add,
                        Left = new ConstInteger { Value = int.MaxValue },
                        Right = new ConstInteger { Value = 1 }
                    }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new ArithmeticInteger
                    {
                        Operation = ArithmeticType.Subtract,
                        Left = new ConstInteger { Value = int.MinValue },
                        Right = new ConstInteger { Value = 1 }
                    }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new ArithmeticInteger
                    {
                        Operation = ArithmeticType.Multiply,
                        Left = new ConstInteger { Value = int.MaxValue },
                        Right = new ConstInteger { Value = 2 }
                    }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new ArithmeticInteger
                    {
                        Operation = ArithmeticType.Divide,
                        Left = new ConstInteger { Value = int.MinValue },
                        Right = new ConstInteger { Value = -1 }
                    }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(
                    errors,
                    Has.Some.Contains("ArithmeticInteger.Operation 不可為 None"));
                Assert.That(
                    errors,
                    Has.Some.Contains("ArithmeticInteger.Operation 不支援 Overwrite"));
                Assert.That(
                    errors,
                    Has.Some.Contains("ArithmeticInteger.Remainder 除數不可為 0"));
                Assert.That(
                    errors,
                    Has.Some.Contains("ArithmeticInteger.Divide 除數不可為 0"));
                Assert.That(
                    errors,
                    Has.Some.Contains(
                        "ArithmeticInteger.Add 常數運算結果超出 Int32 範圍"));
                Assert.That(
                    errors,
                    Has.Some.Contains(
                        "ArithmeticInteger.Subtract 常數運算結果超出 Int32 範圍"));
                Assert.That(
                    errors,
                    Has.Some.Contains(
                        "ArithmeticInteger.Multiply 常數運算結果超出 Int32 範圍"));
                Assert.That(
                    errors,
                    Has.Some.Contains(
                        "ArithmeticInteger.Divide 常數運算結果超出 Int32 範圍"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithValidCardTargetComposition_ReturnsNoErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "valid-card-target-composition";
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new CardIntegerProperty
                    {
                        Card = new PlayingCardOfPlayer
                        {
                            Player = new CardOwner { Card = new ActionCard() }
                        },
                        Property = CardIntegerProperty.CardIntegerValueType.CardPower
                    }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(errors, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithMissingCardTargetDependencies_ReportsErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "invalid-card-target-composition";
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new CardIntegerProperty
                    {
                        Card = new PlayingCardOfPlayer()
                    }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new PlayerIntegerProperty
                    {
                        Player = new CardOwner()
                    }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(
                    errors,
                    Has.Some.Contains("Effects[0].Value.Card.Player 為空"));
                Assert.That(
                    errors,
                    Has.Some.Contains("Effects[1].Value.Player.Card 為空"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithValidEntityRelationshipTargets_ReturnsNoErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "valid-entity-relationship-targets";
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new CharactersOfPlayer
                    {
                        Player = new CharacterOwner
                        {
                            Character = new MainCharacterOfPlayer
                            {
                                Player = new PlayerByFaction
                                {
                                    Faction = Faction.Enemy
                                }
                            }
                        }
                    },
                    Value = new ConstInteger { Value = 1 }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(errors, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithInvalidEntityRelationshipTargets_ReportsErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "invalid-entity-relationship-targets";
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new CharactersOfPlayer
                    {
                        Player = new PlayerByFaction { Faction = Faction.None }
                    },
                    Value = new ConstInteger { Value = 1 }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new CharactersOfPlayer(),
                    Value = new ConstInteger { Value = 1 }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new CharactersOfPlayer
                    {
                        Player = new CharacterOwner()
                    },
                    Value = new ConstInteger { Value = 1 }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new CharactersOfPlayer
                    {
                        Player = new CharacterOwner
                        {
                            Character = new MainCharacterOfPlayer()
                        }
                    },
                    Value = new ConstInteger { Value = 1 }
                });
                card.Data.Effects.Add(new DamageEffect
                {
                    Targets = new CharactersOfPlayer
                    {
                        Player = new PlayerByFaction { Faction = (Faction)999 }
                    },
                    Value = new ConstInteger { Value = 1 }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(
                    errors,
                    Has.Some.Contains(
                        "PlayerByFaction.Faction 必須是 Ally 或 Enemy：None"));
                Assert.That(errors, Has.Some.Contains("Effects[1].Targets.Player 為空"));
                Assert.That(
                    errors,
                    Has.Some.Contains("Effects[2].Targets.Player.Character 為空"));
                Assert.That(
                    errors,
                    Has.Some.Contains(
                        "Effects[3].Targets.Player.Character.Player 為空"));
                Assert.That(
                    errors,
                    Has.Some.Contains(
                        "PlayerByFaction.Faction 必須是 Ally 或 Enemy：999"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithValidCardsOfPlayer_ReturnsNoErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "valid-cards-of-player";
                card.Data.Effects.Add(new DiscardCardEffect
                {
                    TargetCards = new CardsOfPlayer
                    {
                        Player = new CurrentPlayer(),
                        Zone = CardCollectionType.DisposeZone
                    }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(errors, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithInvalidCardsOfPlayer_ReportsErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "invalid-cards-of-player";
                card.Data.Effects.Add(new DiscardCardEffect
                {
                    TargetCards = new CardsOfPlayer
                    {
                        Player = null,
                        Zone = CardCollectionType.None
                    }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(errors, Has.Some.Contains("Effects[0].TargetCards.Player 為空"));
                Assert.That(
                    errors,
                    Has.Some.Contains(
                        "CardsOfPlayer.Zone 必須是有效的一般卡片區域：None"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithValidCardIdentityConditions_ReturnsNoErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "valid-card-identity-conditions";
                card.Data.TransformRules.Add(new CardTransformRule
                {
                    Conditions =
                    {
                        new CardCollectionContainsCondition
                        {
                            CardCollection = new CardsOfPlayer
                            {
                                Player = new CardOwner { Card = new TriggeredCard() },
                                Zone = CardCollectionType.HandCard
                            },
                            Card = new TriggeredCard()
                        },
                        new CardCondition
                        {
                            Card = new PlayingCardOfPlayer
                            {
                                Player = new CardOwner { Card = new TriggeredCard() }
                            },
                            Conditions =
                            {
                                new CardIdentityCondition
                                {
                                    CompareCard = new TriggeredCard()
                                }
                            }
                        }
                    },
                    Operation = new RevertCardTransformOperationData()
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(errors, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_WithCompleteSwordShieldRules_ReturnsNoErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var sword = ScriptableObject.CreateInstance<StandardCardDataScriptable>();
            var shield = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                sword.Data = CardTransformation.SwordShieldTransformationIntegrationTests.CreateSwordWithTransformRules();
                shield.Data = CardTransformation.CardTransformationTestBuilder.CreateCardData(
                    CardTransformation.CardTransformationTestBuilder.AlternateCardId,
                    cost: 2,
                    power: 5);
                _SetCatalogArray(catalog, "_cardAssets", sword);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog))
                    .Concat(ValidationTestMessages.Of(GameDataValidator.ValidateCardTransformRules(
                        sword.Data,
                        "T-019 刀與盾")))
                    .Concat(ValidationTestMessages.Of(GameDataValidator.ValidateCardScriptableTypes(
                        new CardDataScriptableBase[] { sword, shield },
                        System.Array.Empty<DeckScriptable>())))
                    .ToArray();

                Assert.That(errors, Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(sword);
                UnityEngine.Object.DestroyImmediate(shield);
            }
        }

        [Test]
        public void ValidateNestedContent_WithMissingCardIdentityConditionTargets_ReportsErrors()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();

            try
            {
                card.Data.ID = "invalid-card-identity-conditions";
                card.Data.TransformRules.Add(new CardTransformRule
                {
                    Conditions =
                    {
                        new CardCollectionContainsCondition()
                    },
                    Operation = new RevertCardTransformOperationData()
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(
                    errors,
                    Has.Some.Contains(
                        "TransformRules[0].Conditions[0].CardCollection 為空"));
                Assert.That(
                    errors,
                    Has.Some.Contains(
                        "TransformRules[0].Conditions[0].Card 為空"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateLocalization_ReportsMissingAndDuplicateKeys()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();
            var cardBuff = ScriptableObject.CreateInstance<CardBuffScriptable>();
            var localizationData = ScriptableObject.CreateInstance<LocalizationData>();

            try
            {
                card.Data.ID = "missing-card";
                cardBuff.Data.ID = "missing-card-buff";
                _SetCatalogArray(catalog, "_cardAssets", card);
                _SetCatalogArray(catalog, "_cardBuffAssets", cardBuff);

                localizationData.LocalizeCard = new List<LocalizationTitleEntry>
                {
                    _CreateTitleInfoRow("duplicate"),
                    _CreateTitleInfoRow("duplicate")
                };
                localizationData.LocalizeCardBuff = new List<LocalizationTitleEntry>();
                localizationData.LocalizePlayerBuff = new List<LocalizationTitleEntry>();
                localizationData.LocalizePlayer = new List<LocalizationTitleEntry>();
                localizationData.LocalizeKeyWord = new List<LocalizationTitleEntry>();
                localizationData.LocalizeUI = new List<LocalizationInfoEntry>();

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateLocalization(
                    catalog,
                    localizationData,
                    new[]
                    {
                        new PlayerData
                        {
                            ID = "player",
                            NameKey = "missing-player"
                        }
                    }));

                Assert.That(errors, Has.Some.Contains("LocalizeCard 的 Id 重複：duplicate"));
                Assert.That(errors, Has.Some.Contains("CardData[missing-card]"));
                Assert.That(errors, Has.Some.Contains("CardBuffData[missing-card-buff]"));
                Assert.That(errors, Has.Some.Contains("PlayerData[player].NameKey"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
                UnityEngine.Object.DestroyImmediate(cardBuff);
                UnityEngine.Object.DestroyImmediate(localizationData);
            }
        }

        [Test]
        public void PlayCardEffect_ValidatorReportsMissingTargetsAndInvalidSelectionIds()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();
            try
            {
                card.Data.ID = "invalid-play-card";
                card.Data.Effects.Add(new PlayCardEffect());
                card.Data.Effects.Add(new PlayCardEffect
                {
                    TargetCards = new SubSelectedCardCollection { SelectionId = " " }
                });
                card.Data.Effects.Add(new PlayCardEffect
                {
                    TargetCards = new SubSelectedCardCollection { SelectionId = "missing" }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                var errors = ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog));

                Assert.That(errors, Has.Some.Contains("Effects[0].TargetCards 為空"));
                Assert.That(errors, Has.Some.Contains("SubSelectedCardCollection.SelectionId 為空"));
                Assert.That(errors, Has.Some.Contains("找不到 ExistCard 群組：missing"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void PlayCardEffect_ValidatorAcceptsMatchingExistCardSelection()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();
            try
            {
                card.Data.ID = "valid-play-card";
                card.Data.SubSelects.Add(new ExistCardSelectionGroup
                {
                    Id = "chosen",
                    CardCandidates = new SingleCardCollection { TargetCard = new TriggeredCard() },
                    SelectCount = new ConstInteger { Value = 1 },
                    CountRule = CardSelectionCountRule.RequiredAvailable
                });
                card.Data.Effects.Add(new PlayCardEffect
                {
                    TargetCards = new SubSelectedCardCollection { SelectionId = "chosen" }
                });
                _SetCatalogArray(catalog, "_cardAssets", card);

                Assert.That(ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog)), Is.Empty);
                Assert.That(ValidationTestMessages.Of(GameDataValidator.ValidateEffectResolvers(catalog)), Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
            }
        }

        [Test]
        public void ValidateNestedContent_CommonRulesPreserveDiagnosticsAcrossAllAssetKinds()
        {
            var catalog = ScriptableObject.CreateInstance<GameContentCatalog>();
            var card = ScriptableObject.CreateInstance<StandardCardDataScriptable>();
            var cardBuff = ScriptableObject.CreateInstance<CardBuffScriptable>();
            var playerBuff = ScriptableObject.CreateInstance<PlayerBuffDataScriptable>();
            var characterBuff = ScriptableObject.CreateInstance<CharacterBuffDataScriptable>();
            try
            {
                // 同時包含重複條件錯誤與算術錯誤，保護分組順序及訊息去重。
                var conditions = new List<ICondition> { new AllCondition(), new AllCondition() };
                var divisor = new ConstInteger { Value = 0 };
                var effect = new DamageEffect
                {
                    Targets = new NoneCharacters(),
                    Value = new ArithmeticInteger
                    {
                        Operation = ArithmeticType.Divide,
                        Left = new ConstInteger { Value = 1 },
                        Right = divisor
                    }
                };
                card.Data.ID = "diagnostic-card";
                card.Data.TriggeredEffects[CardTriggeredTiming.Drawed] = new[]
                {
                    new ConditionalCardEffect { Conditions = conditions, Effect = effect }
                };
                cardBuff.Data.ID = "diagnostic-card-buff";
                cardBuff.Data.LifeTimeData = new AlwaysLifeTimeCardBuffData();
                cardBuff.Data.BuffEffects[GameTiming.BeforeTurnEnd] = new[]
                {
                    new ConditionalCardBuffEffect { Conditions = conditions, Effect = effect }
                };
                playerBuff.Data.ID = "diagnostic-player-buff";
                playerBuff.Data.MaxLevel = 1;
                playerBuff.Data.LifeTimeData = new AlwaysLifeTimePlayerBuffData();
                playerBuff.Data.BuffEffects[GameTiming.BeforeTurnEnd] = new[]
                {
                    new ConditionalPlayerBuffEffect { Conditions = conditions, Effect = effect }
                };
                characterBuff.Data.ID = "diagnostic-character-buff";
                characterBuff.Data.MaxLevel = 1;
                characterBuff.Data.LifeTimeData = new AlwaysLifeTimeCharacterBuffData();
                characterBuff.Data.BuffEffects[GameTiming.BeforeTurnEnd] = new[]
                {
                    new ConditionalCharacterBuffEffect { Conditions = conditions.ToArray(), Effect = effect }
                };
                _SetCatalogArray(catalog, "_cardAssets", card);
                _SetCatalogArray(catalog, "_cardBuffAssets", cardBuff);
                _SetCatalogArray(catalog, "_playerBuffAssets", playerBuff);
                _SetCatalogArray(catalog, "_characterBuffAssets", characterBuff);

                Assert.That(ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog)), Is.EqualTo(new[]
                {
                    " / CardData 的 AllCondition.Conditions 至少需要一項",
                    " / CardData 的 ArithmeticInteger.Divide 除數不可為 0",
                    " / CardBuffData 的 AllCondition.Conditions 至少需要一項",
                    " / CardBuffData 的 ArithmeticInteger.Divide 除數不可為 0",
                    " / PlayerBuffData 的 AllCondition.Conditions 至少需要一項",
                    " / PlayerBuffData 的 ArithmeticInteger.Divide 除數不可為 0",
                    " / CharacterBuffData 的 AllCondition.Conditions 至少需要一項",
                    " / CharacterBuffData 的 ArithmeticInteger.Divide 除數不可為 0"
                }));

                foreach (var condition in conditions.Cast<AllCondition>())
                    condition.Conditions.Add(new ConstCondition { Value = true });
                divisor.Value = 1;
                Assert.That(ValidationTestMessages.Of(GameDataValidator.ValidateNestedContent(catalog)), Is.Empty);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(catalog);
                UnityEngine.Object.DestroyImmediate(card);
                UnityEngine.Object.DestroyImmediate(cardBuff);
                UnityEngine.Object.DestroyImmediate(playerBuff);
                UnityEngine.Object.DestroyImmediate(characterBuff);
            }
        }

        private static LocalizationTitleEntry _CreateTitleInfoRow(string id)
        {
            return new LocalizationTitleEntry
            {
                Id = id,
                Title = "標題",
                Info = "說明"
            };
        }

        private static void _SetCatalogArray(
            GameContentCatalog catalog,
            string propertyName,
            UnityEngine.Object asset)
        {
            var serializedCatalog = new SerializedObject(catalog);
            var arrayProperty = serializedCatalog.FindProperty(propertyName);
            arrayProperty.arraySize = 1;
            arrayProperty.GetArrayElementAtIndex(0).objectReferenceValue = asset;
            serializedCatalog.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
