using System;
using System.Collections.Generic;

namespace Lilja.ScreenManagement
{
    /// <summary>
    /// プレハブのキーを、インスタンスから読むための口。<see cref="IPrefabScreen{TSelf}"/> が実装する。直接は実装しない。
    /// </summary>
    public interface IPrefabKeySource
    {
        /// <summary> 型に宣言されたプレハブのキー </summary>
        string DeclaredPrefabKey { get; }
    }

    /// <summary>
    /// プレハブを持つ Screen。Screen のクラスに付け、プレハブのキーを static で宣言する。
    /// キーが型から読めるので、インスタンスを作らずに先読みできる。
    /// </summary>
    /// <typeparam name="TSelf">これを付けた Screen 自身の型</typeparam>
    public interface IPrefabScreen<TSelf> : IPrefabKeySource
        where TSelf : IPrefabScreen<TSelf>
    {
        /// <summary>
        /// プレハブのキー。コンテキストの読み込み口（<see cref="IPrefabProvider"/>）に、そのまま渡される。
        /// </summary>
        static abstract string PrefabKey { get; }

        string IPrefabKeySource.DeclaredPrefabKey => TSelf.PrefabKey;
    }

    /// <summary>
    /// シーンの名前を、インスタンスから読むための口。<see cref="ISceneSession{TSelf}"/> が実装する。直接は実装しない。
    /// </summary>
    public interface ISceneNameSource
    {
        /// <summary> 型に宣言されたシーンの名前 </summary>
        string DeclaredSceneName { get; }
    }

    /// <summary>
    /// シーンのアセットを持つ Session。Session のクラスに付け、シーンの名前を static で宣言する。
    /// 付けない Session には、基盤が空のシーンを作る。
    /// </summary>
    /// <typeparam name="TSelf">これを付けた Session 自身の型</typeparam>
    public interface ISceneSession<TSelf> : ISceneNameSource
        where TSelf : ISceneSession<TSelf>
    {
        /// <summary>
        /// シーンの名前。コンテキストの読み込み口（<see cref="ISceneLoader"/>）に、そのまま渡される。
        /// </summary>
        static abstract string SceneName { get; }

        string ISceneNameSource.DeclaredSceneName => TSelf.SceneName;
    }

    /// <summary>
    /// 自分が使うプレハブを、型から宣言できる Session。呼ぶ側は、中身を知らずに、まとめて先読みできる。
    /// </summary>
    /// <typeparam name="TSelf">これを付けた Session 自身の型</typeparam>
    public interface IPreloadableSession<TSelf>
        where TSelf : IPreloadableSession<TSelf>
    {
        /// <summary>
        /// この Session が使うプレハブを、一覧に足す。
        /// </summary>
        static abstract void DeclarePreload(PreloadList list);
    }

    /// <summary>
    /// 先読みするプレハブの一覧。<see cref="IPreloadableSession{TSelf}.DeclarePreload"/> の中で足す。
    /// </summary>
    public sealed class PreloadList
    {
        internal PreloadList() { }

        /// <summary>
        /// Screen のプレハブを足す。
        /// </summary>
        public PreloadList Screen<TScreen>()
            where TScreen : IPrefabScreen<TScreen>
        {
            return Prefab(TScreen.PrefabKey);
        }

        /// <summary>
        /// キーを指定して、プレハブを足す。
        /// </summary>
        public PreloadList Prefab(string prefabKey)
        {
            if (string.IsNullOrEmpty(prefabKey))
            {
                throw new ArgumentException("[Lilja.ScreenManagement] プレハブのキーが空です。", nameof(prefabKey));
            }

            if (!_keys.Contains(prefabKey))
            {
                _keys.Add(prefabKey);
            }

            return this;
        }

        /// <summary>
        /// ほかの Session が宣言したプレハブを、まとめて足す。
        /// </summary>
        public PreloadList Session<TSession>()
            where TSession : IPreloadableSession<TSession>
        {
            // 互いに足し合う宣言で、止まらないようにする
            if (_visited.Add(typeof(TSession)))
            {
                TSession.DeclarePreload(this);
            }

            return this;
        }

        internal IReadOnlyList<string> Keys => _keys;

        private readonly List<string> _keys = new();
        private readonly HashSet<Type> _visited = new();
    }
}
