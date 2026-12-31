using System.Linq;
using Leviathan.Client;
using NUnit.Framework;
using UnityEngine;

namespace Leviathan.Tests
{
    public class BankTests
    {
        [Test] public void OnlyModelsWithASuccessorAreLeftOut()
        {
            var all = new[] { "Trout", "NewTrout", "Cod", "NewSkate", "Guide0" }.Select(n => new GameObject(n)).ToArray();
            try { CollectionAssert.AreEqual(new[] { "NewTrout", "Cod", "NewSkate", "Guide0" }, GameAssets.WithoutSuperseded(all).Select(g => g.name)); } finally { foreach (var g in all) Object.DestroyImmediate(g); }
        }
        [Test] public void AskingForAnOldNameGivesTheNewModel()
        {
            var bank = ScriptableObject.CreateInstance<GameAssets>(); var one = new GameObject("NewTrout"); try { bank.Prefabs = new[] { one }; Assert.AreSame(one, bank.Prefab("Trout")); Assert.IsTrue(bank.Has("Trout")); } finally { Object.DestroyImmediate(one); Object.DestroyImmediate(bank); }
        }
    }
}
