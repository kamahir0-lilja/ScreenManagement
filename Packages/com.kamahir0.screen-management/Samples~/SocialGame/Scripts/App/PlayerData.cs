#nullable enable
using System;
using System.Collections.Generic;

namespace SocialGameSample
{
    // ログインしている間のデータ。画面とは別に持つので、画面が閉じても残る。
    // 多くの画面がずっと使うので、コンストラクタで渡す。呼ぶたびに変わる物（キャラ、ステージの番号など）は、引数で渡す
    public sealed class PlayerData
    {
        public int Coins { get; private set; } = 300;

        public IReadOnlyList<Character> Characters { get; } =
            new[] { new Character("Alice"), new Character("Bob"), new Character("Carol") };

        public string LastBattle { get; private set; } = "No battles yet";

        public event Action? CoinsChanged;

        public void AddCoins(int coins)
        {
            Coins += coins;
            CoinsChanged?.Invoke();
        }

        public void Enhance(Character character)
        {
            AddCoins(-character.EnhanceCost);
            character.Level++;
        }

        public void ApplyBattle(Stage stage, bool isWin)
        {
            var reward = isWin ? stage.Reward : 0;
            LastBattle = $"{stage.Name}: {(isWin ? "Win" : "Lose")} (+{reward} coins)";
            AddCoins(reward);
        }
    }

    public sealed class Character(string name)
    {
        public string Name => name;

        public int Level { get; set; } = 1;

        public int EnhanceCost => Level * 100;
    }
}
