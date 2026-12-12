using System.Collections.Generic;
using NUnit.Framework;

namespace DoA.Tests
{
    /// <summary>
    /// Steam's lobbies while Steam isn't running (EditMode: SteamManager only starts in Play Mode). Every call answers at
    /// once, and nothing calls Steamworks, which throws without Steam. With Steam, lobbies are checked on two PCs
    /// (EDITOR-TODO.md)
    /// </summary>
    public class SteamLobbyServiceTests
    {
        [SetUp]
        public void NoSteam()
        {
            Assume.That(!SteamManager.Initialized);
        }

        [Test]
        public void Started_AnInvalidCall_IsNot()
        {
            // Steam refusing at once gives an invalid call: no answer would ever come, so Y would stay blocked
            Assert.IsFalse(SteamLobbyService.Started(Steamworks.SteamAPICall_t.Invalid));
            Assert.IsTrue(SteamLobbyService.Started(new Steamworks.SteamAPICall_t(5)));
        }

        [Test]
        public void WithoutSteam_IsUnavailable()
        {
            Assert.IsFalse(new SteamLobbyService().Available);
        }

        [Test]
        public void WithoutSteam_CreateAnswersAtOnce_WithNoLobby()
        {
            SteamLobbyService lobbies = new SteamLobbyService();
            LobbyRecorder recorder = new LobbyRecorder();
            lobbies.Created += recorder.Created;

            lobbies.Create(4);

            CollectionAssert.AreEqual(new[] { 0UL }, recorder.Lobbies);
        }

        [Test]
        public void WithoutSteam_JoinAnswersAtOnce_NotEntered()
        {
            SteamLobbyService lobbies = new SteamLobbyService();
            LobbyRecorder recorder = new LobbyRecorder();
            lobbies.Entered += recorder.Entered;

            lobbies.Join(7);

            CollectionAssert.AreEqual(new[] { 7UL }, recorder.Lobbies);
            CollectionAssert.AreEqual(new[] { false }, recorder.Answers);
        }

        [Test]
        public void WithoutSteam_TheRestIsSafe()
        {
            SteamLobbyService lobbies = new SteamLobbyService();

            Assert.AreEqual("", lobbies.GetData(7, "game"));
            Assert.AreEqual(0UL, lobbies.Owner(7));
            Assert.IsFalse(lobbies.Invite(7));
            Assert.DoesNotThrow(() => lobbies.Leave(7));
            Assert.DoesNotThrow(() => lobbies.SetData(7, "game", "doa"));
            Assert.DoesNotThrow(() => lobbies.SetJoinable(7, true));
        }

        [Test]
        public void Search_WithoutSteam_AnswersEmptyAtOnce_WithItsOwnId()
        {
            SteamLobbyService lobbies = new SteamLobbyService();
            List<(int search, int length)> answers = new List<(int search, int length)>();
            lobbies.Found += delegate (int search, ulong[] found) { answers.Add((search, found.Length)); };

            int first = lobbies.Search("1.0", 2);
            int second = lobbies.Search("1.0", 2);

            Assert.AreEqual(first + 1, second, "each search's id is one more than the last's");
            CollectionAssert.AreEqual(new[] { (first, 0), (second, 0) }, answers);
        }

        [Test]
        public void SetPublic_WithoutSteam_DoesNothing()
        {
            SteamLobbyService lobbies = new SteamLobbyService();

            Assert.DoesNotThrow(() => lobbies.SetPublic(7, true));
            Assert.DoesNotThrow(() => lobbies.SetPublic(7, false));
        }

        [Test]
        public void Me_WithoutSteam_IsZero()
        {
            Assert.AreEqual(0UL, new SteamLobbyService().Me);
        }

        class LobbyRecorder
        {
            public readonly List<ulong> Lobbies = new List<ulong>();
            public readonly List<bool> Answers = new List<bool>();

            public void Created(ulong lobby)
            {
                Lobbies.Add(lobby);
            }

            public void Entered(ulong lobby, bool entered)
            {
                Lobbies.Add(lobby);
                Answers.Add(entered);
            }
        }

        // Playtest, 2026-12-12: why an enter failed, from Steam's answer (a closed lobby: its match has started)
        [Test]
        public void Refusal_FromSteamsAnswer()
        {
            Assert.AreEqual(LobbyRefusal.Closed,
                SteamLobbyService.Refusal((uint)Steamworks.EChatRoomEnterResponse.k_EChatRoomEnterResponseNotAllowed));
            Assert.AreEqual(LobbyRefusal.Gone,
                SteamLobbyService.Refusal((uint)Steamworks.EChatRoomEnterResponse.k_EChatRoomEnterResponseDoesntExist));
            Assert.AreEqual(LobbyRefusal.Full,
                SteamLobbyService.Refusal((uint)Steamworks.EChatRoomEnterResponse.k_EChatRoomEnterResponseFull));
            Assert.AreEqual(LobbyRefusal.Banned,
                SteamLobbyService.Refusal((uint)Steamworks.EChatRoomEnterResponse.k_EChatRoomEnterResponseBanned));
            Assert.AreEqual(LobbyRefusal.Unknown,
                SteamLobbyService.Refusal((uint)Steamworks.EChatRoomEnterResponse.k_EChatRoomEnterResponseError));
        }

        [Test]
        public void WithoutSteam_NoMembers_NoFriends_NoRefusal()
        {
            SteamLobbyService lobbies = new SteamLobbyService();
            Assert.AreEqual(0, lobbies.MemberCount(42));
            Assert.IsFalse(lobbies.IsFriend(7));
            Assert.AreEqual(LobbyRefusal.Unknown, lobbies.WhyNotEntered(42));
        }
    }
}
