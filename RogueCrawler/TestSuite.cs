using System;
using System.Collections.Generic;
using System.Text;
using CommandEngine;

namespace RogueCrawler
{
    class TestSuite
    {
        bool IsCharacterLodaded = false;
        CommandModule commands = new CommandModule("\nEnter Next Test Command");
        DungeonCrawlerManager crawlerGame;

        class SeriliazableTest
        {
            int testIntField = 0;
            int testIntProperty { get; set; }
            int testIntReadonly { get; }
            int dontSerialize = 0;

            float testFloatField = 0.0f;

            List<int> testList = new List<int>() { 0, 1, 2, 3, 4 };
            Dictionary<int, int> testDict = new Dictionary<int, int>() { [0] = 0, [1] = 1, [2] = 2 };
        }

        public TestSuite(DungeonCrawlerManager crawler)
        {
            crawlerGame = crawler;

            commands.Add(new ConsoleCommand("load", LoadCharacter));
            commands.Add(new ConsoleCommand("inf", SkillInfluenceTest));
        }

        public void NextTestCommand()
        {
            commands.NextCommand(true);
        }

        public void LoadCharacter(List<string> args)
        {
            var menuMan = crawlerGame.stateManagers[CrawlerState.Menu] as CrawlerMenuManager;
            menuMan.LoadCharacter(args);
            IsCharacterLodaded = !string.IsNullOrEmpty(crawlerGame.player.ObjectName);
        }

        public void SkillInfluenceTest(List<string> args)
        {
            var player = crawlerGame.player;
            player.GetCombatEvasion();
        }
    }
}
