import type { Manual } from '../lib/manual'

/** Keep in step with fr.ts (manual.test.ts). No spoiler: the GM may read it before playing. */
export const en: Manual = {
  groups: [
    {
      title: 'Getting started',
      sections: [
        {
          id: 'overview',
          title: 'What Taleweaver brings you',
          lead: 'Taleweaver assists the Game Master: it keeps count, runs the scenario and plays the enemies. The story and the last word stay yours.',
          parts: [
            {
              title: 'The app handles',
              list: [
                'The story: texts to read, choices, rewards and what comes next.',
                'The fight: initiative, rounds, Urgency, HP, effects, events and the enemies’ AI.',
                'The board: setup, hidden areas and figures.',
                'The campaign: Gold, XP, Disciplines, items, Store and automatic saving.',
                'The rules: a search through the rulebook, during the game.',
              ],
            },
            {
              title: 'The table keeps',
              list: [
                'The physical game: board, figures, cards and dice. The app rolls no dice.',
                'The answers: the app cannot see the table, so it asks you what happens there.',
                'The rulings: its suggestions can be corrected, and when in doubt the book and you prevail.',
              ],
            },
            {
              title: 'Where to start?',
              figure: {
                image: 'home',
                caption: 'The home page.',
                legend: [
                  'Start a scenario: [[home.play]].',
                  'Resume a game where it stopped: [[home.resume]].',
                  'Write your own adventures: [[#workshop]].',
                  'Look a rule up: [[#rules]].',
                  'This help, opened at the section of the page you are on.',
                ],
              },
              list: [
                'You are hosting an evening: [[#evening]].',
                'You are starting or resuming Act 1: [[#act1]].',
                'A player joins, leaves or is away: [[#players]].',
                'You want to write your own adventure: [[#workshop]].',
                'You want to chain short contracts: [[#crawl]].',
              ],
              note: 'The players’ phones are optional: everything can be done from your screen.',
            },
          ],
        },
        {
          id: 'evening',
          title: 'Hosting an evening',
          lead: 'The first time, try a short scenario on your own for a few turns, then delete that game.',
          parts: [
            {
              title: 'Before the players arrive',
              steps: [
                'On the home page, pick a scenario with [[home.play]], or a game with [[home.resume]].',
                'For a new game, set [[options.button]] if needed (variants and difficulty), then [[start.prepare]]. These options cannot be changed later.',
                'If the players will use phones, open [[room.gm.button]] and check that a phone on the same Wi-Fi can join.',
                'To play on a tablet, or show the map to the players, open [[screens.title]] in the game’s banner.',
                'When resuming, open [[comfort.tools.session]] from the ☰ menu: [[comfort.session.tab.next]] lists the material to take out, but reveals what comes next.',
              ],
            },
            {
              title: 'When the evening starts',
              steps: [
                'New game: build the party with the players, then [[preparation.setOut]].',
                'Resumed game: read [[comfort.session.tab.summary]] in [[comfort.tools.session]], then note who is here in [[comfort.session.tab.players]].',
                'Show the player view to those who have a phone.',
              ],
            },
            {
              title: 'During the evening',
              steps: [
                'Read the story and answer the app’s questions: [[#story]].',
                'In an encounter, set up the board and run the turns: [[#encounter]].',
                'For a break, [[comfort.tools.pause]] shows a neutral screen and holds the phones’ requests.',
              ],
            },
            {
              title: 'When the evening ends',
              steps: [
                'Leave a note in [[comfort.session.tab.summary]] for next time.',
                'Follow [[comfort.session.tab.storage]]: it lists each adventurer’s cards and what to keep.',
                'Close the room, then the page. There is nothing to save.',
              ],
            },
          ],
        },
        {
          id: 'act1',
          title: 'Starting or resuming Act 1',
          lead: 'The whole of Act 1 can be played in the app, from the beginning to the end of the Adventure Book.',
          parts: [
            {
              title: 'Starting the Act',
              steps: [
                'Start Act 1 from the home page. The story imposes four adventurers and their starting kits.',
                'Share them between the players. With fewer than four, a player takes several, or you play some.',
                'Choose [[preparation.setOut]]: the story begins.',
              ],
            },
            {
              title: 'Continuing a game of the app',
              text: 'Find it under [[home.games]] and choose [[home.resume]]. It carries on where you left it, even in the middle of a fight. If the players changed, see [[#players]].',
            },
            {
              title: 'Resuming a campaign started without the app',
              text: 'This works at the beginning of any step of the book. Have the Adventure Sheet and the adventurers’ bags at hand, then:',
              steps: [
                'Start Act 1 from the home page with [[start.midway]] ticked.',
                'Copy the Adventure Sheet: Gold, flags, Achievements, cards revealed.',
                'Copy the party: the XP, Disciplines and items of each. While the room is open, each player can do it on their phone.',
                'Give the page of the book you are at, check, then [[midway.setOut]].',
              ],
              note: 'Something forgotten is put right later with [[comfort.tools.correct]], in the ☰ menu, and in the inventory.',
            },
            {
              title: 'At the end of the Act',
              text: 'The app offers an export of the end of the Act: keep that file. It will bring the same party into what follows.',
            },
          ],
        },
        {
          id: 'crawl',
          title: 'Playing in Crawl Mode',
          lead: 'Crawl chains short contracts with no followed story. Everything goes through a company: the party the app keeps from one contract to the next.',
          parts: [
            {
              title: 'Creating a company',
              steps: [
                'Open the [[app.crawl]] tab, then [[crawl.newCompany]].',
                'Keep the suggested name or change it, choose the [[crawl.new.rule]] and the [[crawl.new.startRank]]. [[crawl.rules.ordered]] goes up a Rank after each success; [[crawl.rules.free]] lets you choose the Rank at each contract; [[crawl.rules.epic]] starts at Rank 1 and stops at the first defeat.',
                'The adventurers are made at the first contract, with the Gold and XP the book gives for its Rank, as in any preparation (on the phones or on your screen). The starting Store also sells the Unique Item drawn for this contract.',
              ],
            },
            {
              title: 'At the Vanguard’s office',
              steps: [
                '[[crawl.office.board]] offers three contracts of the company’s Rank. The table chooses one aloud, you decide.',
                'Once per visit, [[crawl.office.redraw]] draws three others. Reloading the page does not change the board.',
                '[[crawl.office.launch]] opens the game. After the first contract the setup is ignored: the company first goes to the contract’s Store, with its Gold and items.',
              ],
              note: 'A contract already won is still offered, marked [[crawl.office.done]], after the others.',
            },
            {
              title: 'Back at the office',
              text: 'At the end of the contract, [[ending.office]] brings you back to the office. A conclusion gives the company its Gold, items and XP, and is written in [[crawl.office.chronicle]]. A Game Over puts it back as it was when the contract was launched: everything it brought is lost. The adventurers rest between contracts.',
            },
            {
              title: 'Company options',
              text: 'Off by default, they are ticked at creation or later on the company’s page, for the next contracts. [[crawl.options.deadline]] gives each contract a limit in rounds, shown during the game; passing it loses the conclusion’s bonus. [[crawl.options.returnEarly]] adds, at the Store steps between two encounters, a choice to give the contract up: what was picked up is kept, the contract counts as failed. [[crawl.options.affixes]] makes some contracts of the board carry a setup twist, told on their card (at night, the tiles are revealed by hand). [[crawl.options.generated]] puts on the board a contract put together from homemade encounters, with its seed: note it down to play the same one again.',
            },
            {
              title: 'Saving, sharing',
              text: '[[crawl.office.export]] gives a file of the company; [[crawl.import]] loads it again, here or on another computer. A company no longer played may be archived.',
            },
          ],
        },
        {
          id: 'players',
          title: 'Players who join, leave or are away',
          lead: 'Players and adventurers are separate: an adventurer keeps their progress when the player changes.',
          parts: [
            {
              title: 'A new player during the campaign',
              steps: [
                'Sum up the story with [[comfort.session.tab.summary]] and the [[play.journal]].',
                'Pick, with the table, the adventurer of the party they take over.',
                'Write their name in [[comfort.session.tab.players]] and save.',
                'If they have a phone, they join the room and you hand them the adventurer with [[room.gm.giveAdventurers]].',
                'Go through the adventurer’s card, equipment and Disciplines with them.',
              ],
              note: 'No adventurer can be created during a game. The party only grows when the scenario says so.',
            },
            {
              title: 'A player is away',
              text: 'In [[comfort.session.tab.players]], untick [[comfort.players.present]] and say who stands in. This leaves the phones as they are: also hand the adventurer over in the room.',
            },
            {
              title: 'A player leaves for good',
              text: 'Remove them with [[room.gm.remove]]. Their adventurer stays in the party: hand it to someone or play it yourself.',
            },
            {
              title: 'A new adventurer brought by the story',
              text: 'They arrive with the scenario. Depending on the case, the app guides you through their Disciplines, items and player. With more than four adventurers available, choose who plays the encounters ([[storyRound.activeGroup]]).',
            },
          ],
        },
      ],
    },
    {
      title: 'Features',
      sections: [
        {
          id: 'preparation',
          title: 'Preparing the party',
          lead: 'Each scenario sets its own starting rules: adventurers allowed or required, party size, Gold, XP and kits.',
          parts: [
            {
              figure: {
                image: 'party',
                caption: 'Preparing the party, before setting out.',
                legend: [
                  'A chosen adventurer: the cross removes them.',
                  'An adventurer without a card, under the name of your choice, when the scenario allows it.',
                  '[[preparation.openRoom]]: everyone chooses on their phone.',
                  '[[preparation.setOut]]: the story begins.',
                  'The party bar: everyone’s HP and XP, always in sight during the game.',
                ],
              },
            },
            {
              list: [
                'Choose yourself, or use [[preparation.openRoom]] so that each player does it on their phone.',
                'Depending on the scenario, each takes a kit, buys cards and learns Disciplines. The app keeps the budget.',
                'Some scenarios accept an adventurer without a card, under any name you like.',
                'If [[preparation.setOut]] is greyed out, the message above the party says what is missing.',
              ],
              note: '[[preparation.showHidden]] reveals surprises of the story, on the phones too.',
            },
            {
              title: 'Playing a Bounty without a campaign',
              list: [
                'Bounties have their own list on the home page. When you launch one, choose its [[start.quickStart]]: Normal or Easy.',
                'The app counts the XP and Gold of each adventurer present, and draws at random the cards the book provides. One Unique Item is put on sale; the rest is free.',
                'After setting out, hand out the free cards from the inventory. A Material can be traded there too.',
              ],
            },
            {
              title: 'Resuming a game in progress',
              list: [
                'For a game begun on paper, or lost: tick [[start.midway]] when you launch.',
                'Copy the Adventure Sheet and the party, then give the page of the book you reached: play always resumes at the start of a step.',
                '[[midway.import]] fills everything from an exported save or the export of an Act’s end. Check, correct, then [[midway.setOut]].',
                'With the room open, each player can copy their adventurer’s sheet on their phone. The rest (step, flags, achievements, story cards) is done here.',
              ],
            },
          ],
        },
        {
          id: 'story',
          title: 'Story, Store and progress',
          lead: 'Between encounters, the game reads like the book.',
          parts: [
            {
              title: 'The story',
              figure: {
                image: 'story',
                caption: 'A scene of the story.',
                legend: [
                  'The text to read at the table.',
                  'The button that moves the story on; at a choice, one answer per way out.',
                ],
              },
              list: [
                '[[play.story]] shows the page to read and the current question. Your answer moves the story on.',
                '[[comfort.tools.reading]], in the ☰ menu, shows the text large for reading aloud.',
                '[[play.journal]] keeps everything that happened.',
                '[[sheet.open]] gathers the campaign’s flags and the hidden cards revealed so far.',
              ],
            },
            {
              title: 'The Story Round',
              list: [
                '[[storyRound.phase.shop]]: buying, selling, trading, upgrades and Disciplines.',
                '[[storyRound.phase.explore]]: Side Quests and the Bounties allowed. The app warns you of the Consumables to be discarded.',
                '[[storyRound.phase.ventureForth]]: the party leaves this round and continues the adventure.',
              ],
            },
            {
              title: 'The inventory',
              text: '[[inventory.open]] opens at any time after setting out: equip, give, use, sell, add a card. A badge flags loot to hand out. For an item “to draw”, draw the real card, then pick it in the app. A Material is traded in from its card during Shop and Train: gold, or an Item Upgrade attached or unlocked.',
            },
          ],
        },
        {
          id: 'encounter',
          title: 'Running an encounter',
          lead: 'The board is in the middle, the current turn beside it, initiative and Urgency on top.',
          parts: [
            {
              title: 'Setting up',
              figure: {
                image: 'setup',
                caption: 'Setting up an encounter.',
                legend: [
                  'The board to lay out: tiles, tokens, enemies and the starting zone.',
                  '[[table.showTable]]: the map alone, full screen or on a second monitor.',
                  'The tabs: combatants, log, and [[play.tabEncounter]] for objectives and special rules.',
                  '[[play.startRound]].',
                ],
              },
              steps: [
                'Build the board as shown. To tick off the material, open [[comfort.session.tab.material]] in [[comfort.tools.session]].',
                'Place the adventurers and read the special rules, in the [[play.tabEncounter]] tab.',
                'Choose [[play.startRound]].',
              ],
            },
            {
              title: 'On an adventurer’s turn',
              figure: {
                image: 'adventurer-turn',
                caption: 'An adventurer’s turn.',
                legend: [
                  'The initiative track: who plays, and who comes next.',
                  'What the app expects from you now.',
                  '[[play.nextTurn]], once the turn is played at the table.',
                ],
              },
              steps: [
                'The player plays at the table.',
                'Touch a figure to note damage, healing, effects and SP (with what each action costs), or to open [[duel.open]]; its sheet takes the tabs’ place, Esc closes it.',
                'If they activate a token or enter a hidden area, touch it on the board to activate or reveal it.',
                'Choose [[play.nextTurn]].',
              ],
            },
            {
              title: 'A selected figure',
              figure: {
                image: 'figure',
                caption: 'An enemy touched on the board: its movement range and its sheet.',
                legend: [
                  'The movement range: the spaces reached with Movement, then by spending SP.',
                  'Movement and what changes it: extra SP, bonus or penalty, FLIGHT. The eye hides the range.',
                  'Quick damage: take off 1 to 5 HP in one touch.',
                ],
              },
              list: [
                'The range is counted from the space where the figure began its turn, even if you already moved it. Once it has moved, the SP spent no longer change.',
                'If the combatant has a card, [[card.show]] shows it large; this button is also in the panel of the current turn.',
              ],
            },
            {
              title: 'On the enemies’ turn',
              figure: {
                image: 'enemy-turn',
                caption: 'An enemy’s turn: the app reads its AI card.',
                legend: [
                  'The condition of the current step, to check on the table.',
                  'The app’s suggestion, from the positions on the board.',
                  'Your answer: the app then gives the instruction to carry out.',
                  '[[ai.auto]]: the app passes by itself the steps it finds false.',
                ],
              },
              steps: [
                'The app reads their card and asks you each condition. Answer from the table.',
                'If positions are followed, it suggests the answer, target and move. Check before accepting.',
                'With [[ai.auto]] ticked, it passes the steps it finds false by itself and stops on the step to play, or whenever it is unsure. The steps passed stay listed; [[ai.correct]] takes back the last one.',
                'Carry out the instruction and resolve the attack, then go to the next turn.',
              ],
            },
            {
              title: 'Resolving an Attack or a Spell',
              steps: [
                'In [[duel.title]], check the attacker, target, dice and situation.',
                'Roll the real dice and touch the faces rolled, or use [[duel.manual]].',
                'The symbol abilities of the equipped weapons are offered like the enemies’ ones; a COMBO tells whether it is on.',
                'Confirm the proposed result: damage, miss or resistance are recorded in one go.',
              ],
            },
            {
              title: 'Finishing',
              figure: {
                image: 'game-bar',
                caption: 'The bar of a game, from left to right.',
                legend: [
                  '[[play.undo]]: undoes the last action.',
                  '[[inventory.open]]: items, equipment and loot to hand out.',
                  '[[room.gm.button]]: the players’ phones.',
                  '[[screens.title]]: a tablet to run the game, or a screen for the table.',
                  '[[gallery.gameTitle]]: the cards, tiles and portraits in play, to show the table.',
                  '[[sheet.open]]: campaign flags and revealed cards.',
                  '[[reference.open]]: the rules search.',
                  '[[comfort.snag.title]]: keeps the spot you are at, to come back to it after the evening.',
                  'The ☰ menu: session, reading, corrections and the GM’s other tools.',
                ],
              },
              text: 'The [[play.tabEncounter]] tab holds the goals, end conditions, Achievements and counters. The app proposes some victories without applying them: declare the others yourself. Rewards and story follow.',
              note: 'If a button is greyed out, a question is often waiting for your answer in the turn panel.',
            },
          ],
        },
        {
          id: 'table',
          title: 'The board and the screens',
          lead: 'The map serves to set up the encounter and, if you wish, to follow the moves.',
          parts: [
            {
              list: [
                'Drag a figure, or touch it then touch a square. It is optional, but the AI suggestions depend on it.',
                'An adventurer carrying a Ranged Weapon shows their Range on their sheet. The eye beside it rings the enemies they may target from their square, Line of Sight included; effects that change the Range are still to count.',
                'A token moves the same way once touched: a rock pushed, somebody to save. [[table.removeToken]] takes it away when a rule says so.',
                '[[table.showTable]] shows the map full screen or opens it in another window, for a second monitor.',
                'To run the game from a tablet: [[screens.title]], [[screens.gm.show]], then scan it with the tablet. The PC stays on and keeps its rights.',
                'For a screen facing the players: [[screens.title]], [[screens.table.show]]. It shows, and allows nothing.',
                '[[gallery.gameTitle]], in the bar, gathers the cards, tiles and portraits in play. The screen icon leaves one on the table screen and the phones until you remove it; one button puts the enemies’ cards there at once.',
                '[[gallery.title]], on the home page, sorts the cards, tiles and portraits by category. The hidden cards only appear when you ask for them.',
                'A QR code works once. Deleting, exporting, the workshop, the room and the QR codes stay on the PC.',
                'The app tries to keep the tablet’s screen on; if it still goes off, lengthen its sleep delay. Use a trusted Wi-Fi.',
              ],
              note: 'The GM’s tablet and the PC’s second window have your rights: whatever is touched there applies. Leave only the table screen to the players.',
            },
          ],
        },
        {
          id: 'room',
          title: 'The players’ room',
          lead: 'It links the phones to the game, so that players follow their adventurer and take some of the typing off you.',
          parts: [
            {
              title: 'Setting it up',
              figure: {
                image: 'room',
                caption: 'The room, open.',
                legend: [
                  'The QR code to scan, with the address and the code to type otherwise.',
                  '[[room.gm.share]]: an adventurer for each player who has none.',
                  'The players’ requests, to accept or refuse.',
                  '[[room.gm.openAsPlayer]]: what the player of this adventurer sees.',
                ],
              },
              steps: [
                'In the game, open [[room.gm.button]], then [[room.gm.open]].',
                'The players, on the same Wi-Fi, scan the QR code or type the address and code. The room takes eight players.',
                'Hand out the adventurers one by one, or use [[room.gm.share]] to give one to each player without any.',
              ],
            },
            {
              title: 'Staying in control',
              list: [
                'The players’ requests appear in the room, with a badge on its button. Accept, refuse or accept all.',
                'You can let them manage their items outside encounters, or accept some kinds of requests automatically, player by player.',
                'SP and exhausted cards ticked by a player apply without validation.',
                '[[room.gm.show]] sends a card to the phones.',
                '[[room.gm.openAsPlayer]] shows you what a player sees, which helps when explaining their view.',
              ],
              note: 'The phones do not receive the scenario’s secrets. Your screen shows some: keep it turned away from the table.',
            },
          ],
        },
        {
          id: 'tools',
          title: 'Correcting and saving time',
          lead: 'A slip can be put right. The GM’s tools are in the game’s ☰ menu.',
          parts: [
            {
              list: [
                '[[play.undo]] (the arrow of the banner) undoes the last action, a player’s included.',
                '[[comfort.revert.line]], in the journal, goes further back and first shows what will be lost.',
                '[[comfort.tools.correct]] changes Gold, XP, a flag, the step and, in a fight, Urgency, round, track or spawns. What the new value would trigger is not played.',
                '[[comfort.tools.several]] applies damage, healing or an effect to several figures at once.',
                '[[comfort.tools.session]] gathers summary, notes, attendance, material, rulings and storage.',
                'With the keyboard, on the computer: Y and N for yes and no, the right arrow to continue or go to the next turn, a digit for a choice, Ctrl+Z to undo. On a tablet these buttons are large, at the bottom of the screen.',
                '[[table.wide]], above the board, gives it the whole width; tapping a figure brings its sheet back.',
                '[[comfort.snag.title]] (the flag of the banner) keeps where you are in one gesture, to look at after the evening in [[comfort.session.tab.snags]].',
                '[[home.backups.title]], beside a game on the home page, takes the game back to an earlier state, even after an update.',
              ],
              note: 'After an update of the app, older actions cannot always be undone.',
            },
          ],
        },
        {
          id: 'rules',
          title: 'Finding a rule',
          lead: 'The search understands questions in French and English. The book’s text is in English.',
          parts: [
            {
              list: [
                'Ctrl+K opens the rules over the current screen. The “?” button of a game and the [[reference.open]] menu lead there too.',
                'Type a question or a word, such as “line of sight”, or browse frequent questions, keywords and contents.',
                'To keep a decision of the table, note it in [[comfort.session.tab.rulings]], with its page.',
              ],
            },
          ],
        },
        {
          id: 'workshop',
          title: 'Creating adventures',
          lead: 'The workshop makes homebrew scenarios and never touches the official ones.',
          parts: [
            {
              figure: {
                image: 'workshop',
                caption: 'The workshop.',
                legend: [
                  '[[workshop.sharing.import]]: a scenario shared by another GM.',
                  '[[workshop.new]]: a blank scenario.',
                  '[[workshop.duplicate]]: start from an existing scenario, the original stays as it is.',
                ],
              },
            },
            {
              figure: {
                image: 'editor',
                caption: 'The editor of a scenario.',
                legend: [
                  'The graph: each step (scene, encounter, Story Round) and its ways out. Choose one to fill its sheet on the right.',
                ],
              },
            },
            {
              steps: [
                'In [[app.workshop]], choose [[workshop.new]], or [[workshop.duplicate]] to start from an official scenario.',
                'Pick its [[workshop.kindLabel]]: a followed story (an Act), a standalone adventure, a bounty, with its difficulty from 1 to 5, or a crawl (Crawl Mode), with its Rank from 1 to 7. A bounty is not launched on its own: a Story Round offers it when its difficulty allows. Crawls are played in the [[app.crawl]] tab ([[#crawl]]); their Store is given once for the whole scenario, and each Story Round without a Store of its own sells it. Official scenarios are grouped by type; those marked [[workshop.wip]] cannot be played yet.',
                'Link scenes, encounters and Story Rounds on the graph, then fill in their sheets.',
                'Draw each encounter’s map with [[workshop.map.open]]: tiles, tokens, enemies, start and hidden areas.',
                'Add events, hidden texts and the party’s starting rules.',
                'Fix the problems flagged, then [[workshop.test]]. This creates a game, to delete afterwards from the home page.',
                'To see an encounter as printed without leaving its sheet, open [[workshop.preview.open]].',
                'If needed, print the booklet or download it as a PDF.',
                'To share a scenario, export it from its card (download icon): the other GM chooses [[workshop.sharing.import]] in their workshop. The imported scenario comes beside theirs, under a free name; it needs the same content packs.',
              ],
              note: 'Duplicating or printing an official scenario reveals its content. Such copies are for personal use only.',
            },
          ],
        },
      ],
    },
    {
      title: 'When you need it',
      sections: [
        {
          id: 'help',
          title: 'Saves and troubleshooting',
          lead: 'Every action is saved at once on the GM’s PC.',
          parts: [
            {
              title: 'Your games',
              list: [
                'They are listed on the home page. The bin deletes them for good.',
                'By default their files are in %APPDATA%\\Middara\\saves: copy that folder to back them up.',
                'With Taleweaver.exe, your scenarios are in %APPDATA%\\Middara\\scenarios. On Linux, games and scenarios are in ~/.config/Middara. Replacing the app with a newer version keeps them.',
                'At the end of an adventure, you can retry the last encounter or start over. The finished game is kept.',
              ],
            },
            {
              title: 'A phone cannot join the room',
              list: [
                'Check that it is on the same Wi-Fi, not on mobile data, and that the room is open.',
                'Allow the app through the Windows firewall on private networks (it is listed as Taleweaver, or as Node.js when run from the code).',
                'If the room offers several addresses, try another. Turn off any VPN.',
                'The GM’s PC must stay on, with the app running.',
              ],
            },
            {
              title: 'The app is wrong or stuck',
              list: [
                'First look for a question waiting, in the turn panel or below the story.',
                'Undo, or use [[comfort.tools.correct]].',
                'If a page shows a loading error, check that the app’s server is running, then reload. The game is untouched.',
                'As a last resort, play the disputed point by the book, then enter the result.',
              ],
            },
          ],
        },
      ],
    },
  ],
}
