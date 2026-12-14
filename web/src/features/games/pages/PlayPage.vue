<script setup lang="ts">
import { companyShop, companyShopNode } from '../lib/companyShop'
import { atNight, roundsPlayed } from '../lib/contractTerms'
import { computed, provide, ref, watch } from 'vue'
import { useI18n } from 'vue-i18n'
import { storeToRefs } from 'pinia'
import Button from 'primevue/button'
import Message from 'primevue/message'
import ProgressSpinner from 'primevue/progressspinner'
import Tab from 'primevue/tab'
import TabList from 'primevue/tablist'
import TabPanel from 'primevue/tabpanel'
import TabPanels from 'primevue/tabpanels'
import Tabs from 'primevue/tabs'
import { useRouter } from 'vue-router'
import { strikesOfTurn, unfinishedFigures, useAiAdvice, useAutoAnswer } from '@/features/ai'
import { useCombatants, useItems } from '@/features/catalog'
import { DuelDialog } from '@/features/duel'
import { RoomPanel, roomGmApi } from '@/features/room'
import { ApiError } from '@/shared/api/http'
import { isHostDevice } from '@/shared/lib/screen'
import { showToPlayersKey, type DisplayedPicture, type ShowToPlayers } from '@/shared/lib/showToPlayers'
import { GamePicturesDialog } from '@/features/gallery'
import { InventoryDialog } from '@/features/inventory'
import { useScenario } from '@/features/scenarios'
import { boardLayout, TableSelection, TableView, useBoardPieces, type Selection } from '@/features/table'
import { figureLabel } from '@/shared/lib/figureNames'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'
import { useTouch } from '@/shared/lib/touch'
import { useWakeLock } from '@/shared/lib/wakeLock'
import { useGame, useGameCommand } from '../api/queries'
import type { PreparationCommand } from '../api/preparation'
import type { Answer, Cell, EncounterCommand, ItemCommand, PartyCommand, TableCommand } from '../api/types'
import type { HeldBy } from '../lib/initiativeTrack'
import CombatantList from '../components/encounter/CombatantList.vue'
import EncounterBar from '../components/encounter/EncounterBar.vue'
import EncounterGoals from '../components/encounter/EncounterGoals.vue'
import TurnCard from '../components/encounter/TurnCard.vue'
import AbraxisPanel from '../components/AbraxisPanel.vue'
import ArrivalPanel from '../components/ArrivalPanel.vue'
import ReequipNotice from '../components/ReequipNotice.vue'
import CountersBar from '../components/encounter/CountersBar.vue'
import EncounterTrackers from '../components/encounter/EncounterTrackers.vue'
import ThumbBar from '../components/encounter/ThumbBar.vue'
import TurnTools from '../components/encounter/TurnTools.vue'
import { currentTurn } from '../lib/currentTurn'
import { shortId } from '../lib/ids'
import { useShortcuts } from '../lib/shortcuts'
import { useFigureNames } from '../lib/useFigureNames'
import { proposedAuthor, withAuthor } from '../lib/play'
import AlliesPanel from '../components/encounter/AlliesPanel.vue'
import PreparationPanel from '../components/preparation/PreparationPanel.vue'
import MidwayPanel from '../components/midway/MidwayPanel.vue'
import AchievementList from '../components/AchievementList.vue'
import AdventureSheetDialog from '../components/AdventureSheetDialog.vue'
import EndingPanel from '../components/EndingPanel.vue'
import GameBar from '../components/GameBar.vue'
import GameJournal from '../components/GameJournal.vue'
import PartyHud from '../components/PartyHud.vue'
import PromptPanel from '../components/PromptPanel.vue'
import StoryRoundPanel from '../components/StoryRoundPanel.vue'
import { storeItems } from '../lib/storyRound'
import { arrivedCombatants } from '../lib/arrivals'
import { cardsInPlay } from '../lib/cardsInPlay'
import { urgencyMax } from '../lib/options'
import { useErrorText } from '../lib/useErrorText'
import { encounterOver as isEncounterOver, storyPage } from '../lib/storyPage'
import ConsumablesDialog from '../components/comfort/ConsumablesDialog.vue'
import CorrectionDialog from '../components/comfort/CorrectionDialog.vue'
import EncounterWatch from '../components/comfort/EncounterWatch.vue'
import PauseScreen from '../components/comfort/PauseScreen.vue'
import ReadingDialog from '../components/comfort/ReadingDialog.vue'
import RevertDialog from '../components/comfort/RevertDialog.vue'
import SessionDialog from '../components/comfort/SessionDialog.vue'
import SnagDialog from '../components/comfort/SnagDialog.vue'
import SeveralDialog from '../components/comfort/SeveralDialog.vue'
import { consumablesAtRisk, waitingFor } from '../lib/comfort'

/**
 * The GM's view. In an encounter: the table in the middle, and beside it the turn being played
 * (always in view) above tabs for the combatants, the journal and the encounter's goals.
 * Between encounters: the story, read like a book, with its question.
 */
const props = defineProps<{ id: string }>()

const { t } = useI18n()
const { language } = storeToRefs(usePreferences())
const host = isHostDevice()
useWakeLock()
/** A tablet: no keyboard, the frequent buttons go under the thumb. */
const touch = useTouch()
const { wideBoard } = storeToRefs(usePreferences())
// A tablet sleeps and loses the hub's pushes: it reads the game again by itself
const game = useGame(() => props.id, host ? {} : { refreshEvery: 10_000 })
/**
 * An error that replaces the page: nothing to show, or no right to it any more. A lost network keeps the page, and
 * what the GM was typing.
 */
const blocked = computed(() => {
  const error = game.error.value
  if (!game.isError.value) return false
  return !game.data.value || (error instanceof ApiError && error.status < 500)
})
const unlinked = computed(() => !host && game.error.value instanceof ApiError && game.error.value.status === 403)
const screensOpen = ref(false)
const state = computed(() => game.data.value?.state)
const encounter = computed(() => state.value?.encounter)
/** Combatants that appeared during this encounter: shown to place, never kept secret. */
const arrived = computed(() => arrivedCombatants(state.value?.log))
// Between encounters: the page being read (the whole journal is in its own tab)
const storyTab = ref('page')
const page = computed(() => storyPage(state.value?.log ?? []))
/** Adventurers not on the board yet: the encounter has no starting zone (or it is too small) */
const unplaced = computed(
  () => encounter.value?.adventurers.filter((a) => !a.position && !a.defeated).map((a) => a.name) ?? [],
)
/** An end condition was reached: what follows (grade, reward, choice) is the story again, not the table. */
const encounterOver = computed(() => !!encounter.value && isEncounterOver(state.value?.log ?? []))
// During a Bounty played from a Story Round, its own scenario holds the nodes read
const scenario = useScenario(() => state.value?.bounty?.scenario ?? game.data.value?.scenario)
const campaignScenario = useScenario(() => game.data.value?.scenario)
const node = computed(() => {
  const found = scenario.data.value?.nodes.find((n) => n.id === encounter.value?.node)
  // A contract at night (crawl-spec C6): the fog over every tile, as the API plays it
  return state.value?.options?.company?.affix === 'night' && !state.value.bounty
    ? atNight(found, (ref) => pieces.data.value?.tiles[ref])
    : found
})
/** A company's contract: its affix and the Vanguard's deadline (crawl-spec C2, C6). */
const contractTerms = computed(() => {
  const company = state.value?.options?.company
  if (!company || (!company.roundLimit && !company.affix)) return null
  return { affix: company.affix, limit: company.roundLimit, rounds: roundsPlayed(state.value?.log ?? []) }
})
const cards = useCombatants(() =>
  encounter.value ? cardsInPlay(encounter.value, state.value?.campaign.party ?? []) : [],
)

useFigureNames(encounter, cards)

const command = useGameCommand(() => props.id)

// The AI helper reads the board as the table draws it.
const pieces = useBoardPieces()
const layout = computed(() =>
  encounter.value ? boardLayout(node.value, encounter.value, pieces.data.value) : undefined,
)
/** Figures on the table (placed, not under the fog). */
const shownFigures = computed(() => (layout.value ? new Set(layout.value.figures.map((f) => f.id)) : undefined))
const ai = useAiAdvice(
  () => props.id,
  layout,
  encounter,
  cards,
  () => state.value?.log ?? [],
  () => state.value?.prompt,
  () => node.value?.tokens,
)
/** "totem:blue" → "Totem bleu". */
function tokenLabel(key: string) {
  const [kind = key, color] = key.split(':')
  const name = kind.charAt(0).toUpperCase() + kind.slice(1)
  return color ? t('workshop.print.tokenLabel', { name, color: t(`workshop.map.color.${color}`, color) }) : name
}
const { textOf } = useErrorText()
const commandError = computed(() => textOf(command.error.value))

function preparationCommand(value: PreparationCommand) {
  command.mutate({ kind: 'preparation', command: value })
}

function sendAnswer(value: Answer) {
  command.mutate({ kind: 'answer', answer: value, at: state.value?.log.length })
}

/** Explore discards the Consumables left: their list first (play-spec M18). */
const consumablesOpen = ref(false)
function answer(value: Answer) {
  const campaign = state.value?.campaign
  if (campaign && state.value?.prompt?.kind === 'storyRound' && value.option === 'explore') {
    const typeOf = (id: string) => catalogItems.data.value?.find((i) => i.id === id)?.type
    if (consumablesAtRisk(campaign, typeOf).length) {
      consumablesOpen.value = true
      return
    }
  }
  sendAnswer(value)
}

function tableCommand(value: TableCommand) {
  command.mutate({ kind: 'table', command: value })
}

/** Who did what is being reported: read from the turn and the reaction under way (no GM choice). */
function encounterCommand(value: EncounterCommand) {
  command.mutate({ kind: 'encounter', command: withAuthor(value, proposedAuthor(encounter.value)) })
}
const arriving = computed(() => {
  const prompt = state.value?.prompt
  return prompt?.kind === 'arrival' ? state.value?.campaign.party.find((a) => a.name === prompt.instance) : undefined
})

/**
 * A group's figures play one after the other: while one still has an Attack to resolve or a move to apply
 * (what the app follows), the next one's question waits. The GM can end its turn anyway.
 */
const finishedByGm = ref<{ turn: string; figures: string[] }>({ turn: '', figures: [] })
const turnKey = computed(
  () => `${encounter.value?.round ?? 0}|${state.value?.log.filter((e) => e.code === 'turn').length ?? 0}`,
)
const waiting = computed(() => {
  const e = encounter.value
  const log = state.value?.log
  if (!e || !log || state.value?.prompt?.kind !== 'aiCondition') return []
  const ended = finishedByGm.value.turn === turnKey.value ? finishedByGm.value.figures : []
  return unfinishedFigures(
    ai.advice.value,
    strikesOfTurn(log),
    (id) => e.combatants.find((c) => c.instance === id)?.position,
    currentTurn(e, log).acting,
  ).filter((f) => !ended.includes(f))
})
function finishFigure(figure: string) {
  const same = finishedByGm.value.turn === turnKey.value
  finishedByGm.value = { turn: turnKey.value, figures: [...(same ? finishedByGm.value.figures : []), figure] }
}

/** The AI's auto mode: the false steps answered by the board, the GM keeps the step to play and every doubt. */
const { autoAi } = storeToRefs(usePreferences())
const auto = useAutoAnswer({
  enabled: autoAi,
  prompt: () => state.value?.prompt,
  suggestion: () => ai.condition.value,
  blocked: () => command.isPending.value || !!encounter.value?.reactions?.length || waiting.value.length > 0,
  at: () => state.value?.log.length ?? 0,
  turn: () => turnKey.value,
  answer: () => sendAnswer({ option: 'no' }),
  undo: () => command.mutate({ kind: 'undo' }),
})

/** Board reports (damage, tokens…) are refused while a question other than an AI step is pending. */
const reportsLocked = computed(
  () => command.isPending.value || (!!state.value?.prompt && state.value.prompt.kind !== 'aiCondition'),
)

const selected = ref<Selection | null>(null)
const tab = ref('combatants')
/** The duel window, the figure it opened with, and the target the AI picked if any. */
const duel = ref<string | null>(null)
const duelTarget = ref<string | null>(null)
const duelSpell = ref(false)
const duelStrike = ref<string>()
const dueling = ref(false)

function openDuel(figure: string, target?: string, spell = false, strike?: string) {
  duelStrike.value = strike
  duel.value = figure
  duelTarget.value = target ?? null
  duelSpell.value = spell
  dueling.value = true
}

/** "@victory" and "@defeat", the workshop's endings, in words; any other ending as it is. */
function endingLabel(ending: string | undefined) {
  if (ending === '@victory') return t('play.endVictory')
  if (ending === '@defeat') return t('play.endDefeat')
  if (ending === '@abandoned') return t('play.endAbandoned')
  return ending ?? ''
}

/** The party's items, in their own window. */
const inventoryOpen = ref(false)
const roomOpen = ref(false)
/** The phone holding each adventurer (the room's), shown on the initiative track. */
const heldBy = ref<Record<string, HeldBy>>({})
/** Requests of the players waiting for the GM (room-spec §6.2): a badge on the Room button. */
const pendingRequests = ref(0)
/** While the room is open, the cards of the page can be shown on the phones (room-spec §7.5). */
const roomIsOpen = ref(false)
const players = ref<{ id: string; name: string }[]>([])
/** The pictures left on the players' screens. */
const display = ref<DisplayedPicture[]>([])
const picturesOpen = ref(false)
const sheetOpen = ref(false)
/** The scenario being read: the Bounty's, during one. */
const readScenario = computed(() => state.value?.bounty?.scenario ?? game.data.value?.scenario ?? '')
/** Was there an encounter to try again? */
const fought = computed(() => !!state.value?.log.some((line) => line.code === 'encounter'))
provide(
  showToPlayersKey,
  computed<ShowToPlayers | null>(() =>
    roomIsOpen.value
      ? {
          players: players.value,
          show: (image, caption, player) => roomGmApi.show(props.id, image, caption, player),
          display: display.value,
          setDisplay: async (pictures) => {
            display.value = (await roomGmApi.display(props.id, pictures)).display
          },
        }
      : null,
  ),
)
const toHandOut = computed(() => state.value?.campaign.unassigned?.length ?? 0)

function itemCommand(value: ItemCommand) {
  command.mutate({ kind: 'items', command: value })
}

/** A Story Round between encounters (not while a Side Quest is played): its panel, and its Store in the inventory. */
const storyRoundNode = computed(() => {
  const round = state.value?.campaign.storyRound
  if (!round || round.phase === 'sideQuest' || encounter.value) return undefined
  const scenario = campaignScenario.data.value
  const company = state.value?.options?.company
  const node =
    round.node === companyShopNode && company && scenario
      ? companyShop(scenario, company.rank, company.rule)
      : scenario?.nodes.find((n) => n.id === round.node)
  // A Crawl's Story Round without a Store of its own sells the scenario's
  return node && !node.store && scenario?.store ? { ...node, store: scenario.store } : node
})
const catalogItems = useItems()
const store = computed(() => {
  const round = storyRoundNode.value
  const campaign = state.value?.campaign
  if (!round?.store || !campaign || campaign.storyRound?.phase !== 'shop') return null
  // A Unique Item bought is gone from the Store (limit 1)
  const uniques = (campaign.storeUniques?.[round.id] ?? []).filter((id) => !campaign.items.includes(id))
  return storeItems(round.store, catalogItems.data.value ?? [], uniques).map((i) => i.id)
})

function partyCommand(value: PartyCommand) {
  command.mutate({ kind: 'party', command: value })
}

// The GM's tools (play-spec lot 5)
const correctOpen = ref(false)
const severalOpen = ref(false)
const sessionOpen = ref(false)
const readingOpen = ref(false)
const snagOpen = ref(false)
const revertLine = ref<number | null>(null)
useShortcuts(() => !game.data.value?.table.paused)
/** Where a snag is noted: enough to find the moment again, the ids included. */
const whereNow = computed(() => {
  const s = state.value
  if (!s) return ''
  const at = s.encounter?.node ?? s.campaign.currentNode
  const step = scenario.data.value?.nodes.find((n) => n.id === at)
  const e = inFight.value ? s.encounter : undefined
  return [
    pick(step?.name ?? step?.title, language.value),
    at,
    e && (e.round ? t('play.round', { round: e.round }) : t('play.notStarted')),
    e?.round
      ? s.prompt?.instance
        ? figureLabel(s.prompt.instance)
        : waitedName.value || figureLabel(shortId(e.initiativeTrack[e.currentTurn] ?? ''))
      : undefined,
    pick(s.prompt?.question, language.value),
  ]
    .filter(Boolean)
    .join(' · ')
    .slice(0, 400)
})
/** The question the turn card shows now (none while a reaction interrupts the turn). */
const shownPrompt = computed(() =>
  encounter.value?.reactions?.length && state.value?.prompt?.kind === 'aiCondition' ? undefined : state.value?.prompt,
)
const inFight = computed(() => !!encounter.value && !encounterOver.value)
// The last blow may end the encounter before the duel closes
watch(inFight, (fighting) => {
  if (!fighting) dueling.value = false
})
const tools = computed(() => [
  { label: t('comfort.tools.session'), icon: 'pi pi-calendar', command: () => (sessionOpen.value = true) },
  { label: t('comfort.tools.reading'), icon: 'pi pi-book', command: () => (readingOpen.value = true) },
  {
    label: t('comfort.tools.correct'),
    icon: 'pi pi-pencil',
    disabled: !!state.value?.preparation || state.value?.status === 'Finished',
    command: () => (correctOpen.value = true),
  },
  {
    label: t('comfort.tools.several'),
    icon: 'pi pi-clone',
    disabled: !inFight.value,
    command: () => (severalOpen.value = true),
  },
  {
    label: t('comfort.tools.pause'),
    icon: 'pi pi-pause',
    command: () => tableCommand({ type: 'pause', paused: true }),
  },
])
const seatNames = computed(() => Object.fromEntries(Object.entries(heldBy.value).map(([a, seat]) => [a, seat.name])))
/** "Waiting for" (play-spec M15): the adventurer, and who plays them tonight. */
const waitedName = computed(() =>
  !state.value || state.value.preparation || state.value.status === 'Finished' ? undefined : waitingFor(state.value),
)
const waited = computed(() => {
  const name = waitedName.value
  if (name === undefined) return null
  if (!name) return t('comfort.waitingGm')
  const at = game.data.value?.table.players.find((p) => p.adventurer === name)
  const player = (at?.present === false ? at.tonight : at?.player) || seatNames.value[name]
  return player ? `${name} (${player})` : name
})
const hud = computed(() => ({
  party: state.value?.campaign.party ?? [],
  pieces: pieces.data.value,
  gold: state.value?.campaign.gold ?? 0,
  waiting: waited.value,
  waitedName: waitedName.value,
}))
const router = useRouter()
// The second window is the computer's: on the tablet it would be one more view with the GM's rights
const tableUrl = computed(() => (host ? router.resolve({ name: 'table', params: { id: props.id } }).href : undefined))

function moveFigure(figure: string, to: Cell) {
  encounterCommand({ type: 'move', figure, to })
}
</script>

<template>
  <main class="play">
    <div v-if="game.isPending.value" class="center">
      <ProgressSpinner :aria-label="t('common.loading')" />
    </div>
    <Message v-else-if="blocked" :severity="unlinked ? 'warn' : 'error'">
      {{ unlinked ? t('screens.gmUnlinked') : t('common.error', { message: game.error.value?.message ?? '' }) }}
    </Message>
    <template v-else-if="state && game.data.value">
      <Teleport defer to="#app-bar">
        <GameBar
          :title="pick(campaignScenario.data.value?.title, language) || game.data.value.scenario"
          :bounty="
            state.bounty
              ? t('storyRound.bountyPlaying', { name: pick(scenario.data.value?.title, language) })
              : undefined
          "
          :preparing="!!state.preparation"
          :to-hand-out="toHandOut"
          :requests="pendingRequests"
          :on-show="roomIsOpen ? display.length : 0"
          :revealed="state.campaign.revealedHiddenCards.length"
          :can-undo="game.data.value.canUndo && !command.isPending.value"
          :undo-blocked="!!game.data.value.undoBlocked"
          :tools="tools"
          @undo="command.mutate({ kind: 'undo' })"
          @inventory="inventoryOpen = true"
          @room="roomOpen = true"
          @screens="screensOpen = true"
          @pictures="picturesOpen = true"
          @sheet="sheetOpen = true"
          @snag="snagOpen = true"
        />
      </Teleport>
      <Message v-if="game.isError.value" severity="warn" :closable="false">{{ t('screens.offline') }}</Message>
      <Message
        v-if="contractTerms && (!inFight || state.preparation)"
        :severity="contractTerms.limit && contractTerms.rounds > contractTerms.limit ? 'warn' : 'secondary'"
        :closable="false"
        size="small"
      >
        <template v-if="contractTerms.affix">
          <strong :title="t(`crawl.affixHint.${contractTerms.affix}`)">{{
            t(`crawl.affix.${contractTerms.affix}`)
          }}</strong>
          <template v-if="contractTerms.limit"> · </template>
        </template>
        <template v-if="contractTerms.limit">
          {{ t('crawl.clock', { rounds: contractTerms.rounds, limit: contractTerms.limit }) }}
          <template v-if="contractTerms.rounds > contractTerms.limit"> · {{ t('crawl.clockLate') }}</template>
        </template>
      </Message>
      <PartyHud v-if="!inFight || state.preparation" v-bind="hud" show-xp />
      <Message v-if="commandError" severity="error" closable @close="command.reset()">{{ commandError }}</Message>
      <ReequipNotice
        :campaign="state.campaign"
        :busy="command.isPending.value"
        @command="encounterCommand"
        @inventory="inventoryOpen = true"
      />
      <ArrivalPanel
        v-if="arriving"
        :member="arriving"
        :gold="state.campaign.gold"
        :to-hand-out="toHandOut"
        :busy="command.isPending.value"
        @party="partyCommand"
        @inventory="inventoryOpen = true"
        @room="roomOpen = true"
      />
      <PauseScreen
        v-if="game.data.value.table.paused"
        resumable
        :busy="command.isPending.value"
        @resume="tableCommand({ type: 'pause', paused: false })"
      />
      <CorrectionDialog
        v-model:open="correctOpen"
        :state="state"
        :nodes="scenario.data.value?.nodes ?? []"
        :busy="command.isPending.value"
        :error="commandError"
        @command="encounterCommand"
      />
      <SessionDialog
        v-model:open="sessionOpen"
        :game-id="id"
        :state="state"
        :table="game.data.value.table"
        :nodes="scenario.data.value?.nodes ?? []"
        :seats="seatNames"
        :busy="command.isPending.value"
        @command="tableCommand"
      />
      <SnagDialog
        v-model:open="snagOpen"
        :where="whereNow"
        :busy="command.isPending.value"
        @keep="(text) => tableCommand({ type: 'note', kind: 'snag', text, where: whereNow })"
      />
      <ReadingDialog v-model:open="readingOpen" :page="page" :names="state.campaign.party.map((a) => a.name)" />
      <SeveralDialog
        v-if="encounter"
        v-model:open="severalOpen"
        :encounter="encounter"
        :locked="reportsLocked"
        @command="encounterCommand"
      />
      <ConsumablesDialog
        v-model:open="consumablesOpen"
        :campaign="state.campaign"
        :busy="command.isPending.value"
        @command="itemCommand"
        @confirm="sendAnswer({ option: 'explore' })"
      />
      <RevertDialog
        v-model:line="revertLine"
        :log="state.log"
        :actions="game.data.value.actions"
        :busy="command.isPending.value"
        @confirm="(actions, outOf) => tableCommand({ type: 'revert', actions, outOf })"
      />
      <AdventureSheetDialog
        :id="id"
        v-model:open="sheetOpen"
        :state="state"
        :variables="campaignScenario.data.value?.variables ?? []"
      />
      <RoomPanel
        v-model:open="roomOpen"
        v-model:screens="screensOpen"
        :game-id="id"
        :party="state.campaign.party"
        :active-group="state.campaign.activeGroup"
        :stash="[...state.campaign.stash, ...state.campaign.unassigned]"
        @seats="(seats) => (heldBy = seats)"
        @pending="(count) => (pendingRequests = count)"
        @players="(list) => (players = list)"
        @open="(open) => (roomIsOpen = open)"
        @display="(pictures) => (display = pictures)"
      />
      <GamePicturesDialog
        v-model:open="picturesOpen"
        :game-id="id"
        :version="game.dataUpdatedAt.value"
        @room="roomOpen = true"
      />
      <InventoryDialog
        v-model:open="inventoryOpen"
        :campaign="state.campaign"
        :encounter="encounter && !encounterOver ? encounter : undefined"
        :node="node"
        :busy="command.isPending.value"
        :error="commandError"
        :store="store"
        @command="itemCommand"
      />

      <MidwayPanel
        v-if="state.preparation?.midway"
        :preparation="state.preparation"
        :campaign="state.campaign"
        :scenario="campaignScenario.data.value"
        :busy="command.isPending.value"
        @command="preparationCommand"
      />
      <PreparationPanel
        v-else-if="state.preparation"
        :preparation="state.preparation"
        :party="state.campaign.party"
        :held-by="heldBy"
        :room-open="roomIsOpen"
        :busy="command.isPending.value"
        @command="preparationCommand"
        @room="roomOpen = true"
      />
      <!-- Encounter: table in the middle, turn and tabs beside it -->
      <template v-else-if="encounter && !encounterOver">
        <EncounterBar
          :encounter="encounter"
          :node="node"
          :disabled="!!state.prompt || !!encounter.reactions?.length || command.isPending.value"
          movable
          :next-elsewhere="touch"
          :held-by="heldBy"
          :urgency-max="urgencyMax(state.options)"
          :busy="command.isPending.value"
          @next-turn="encounterCommand({ type: 'nextTurn' })"
          @move-card="(card, by) => encounterCommand({ type: 'moveInitiative', card, by })"
        >
          <PartyHud v-bind="hud" :gold="undefined" />
          <!-- The contract's terms, on the bar rather than a line of their own -->
          <span
            v-if="contractTerms"
            class="contract"
            :class="{ late: contractTerms.limit && contractTerms.rounds > contractTerms.limit }"
            :title="
              [
                contractTerms.affix && t(`crawl.affixHint.${contractTerms.affix}`),
                contractTerms.limit && contractTerms.rounds > contractTerms.limit && t('crawl.clockLate'),
              ]
                .filter(Boolean)
                .join(' ') || undefined
            "
          >
            <template v-if="contractTerms.affix">{{ t(`crawl.affix.${contractTerms.affix}`) }}</template>
            <template v-if="contractTerms.affix && contractTerms.limit"> · </template>
            <template v-if="contractTerms.limit">{{
              t('crawl.clock', { rounds: contractTerms.rounds, limit: contractTerms.limit })
            }}</template>
          </span>
        </EncounterBar>
        <div class="encounter" :class="{ wide: wideBoard && !selected }">
          <TableView
            v-model:selected="selected"
            v-model:wide="wideBoard"
            foldable
            class="table"
            :node="node"
            :encounter="encounter"
            :cards="cards"
            :locked="reportsLocked"
            :hint="ai.hint.value"
            :arrived="arrived"
            :party="state.campaign.party"
            :window-url="tableUrl"
            selection-outside
            @command="encounterCommand"
            @duel="openDuel"
          >
            <template #head>
              <EncounterBar :encounter="encounter" :node="node" :urgency-max="urgencyMax(state.options)" readonly />
              <CountersBar :counters="state.campaign.counters" />
              <Message v-if="commandError" severity="error" closable @close="command.reset()">{{
                commandError
              }}</Message>
            </template>
          </TableView>
          <aside class="side">
            <AbraxisPanel
              v-if="state.abraxis"
              :game="state.abraxis"
              :pending="command.isPending.value"
              @answer="answer"
            />
            <TurnCard
              v-else
              class="turn"
              :encounter="encounter"
              :log="state.log"
              :prompt="shownPrompt"
              :cards="cards"
              :pending="command.isPending.value"
              :suggestion="ai.condition.value"
              :answered-below="touch && !waiting.length"
              :advice="ai.advice.value"
              :skipped="auto.skipped.value"
              :correctable="auto.correctable.value && !command.isPending.value"
              :waiting="waiting"
              @answer="answer"
              @correct="auto.correct()"
              @finish="finishFigure"
              @duel="openDuel"
              @move="moveFigure"
            />
            <EncounterWatch
              :encounter="encounter"
              :node="node"
              :campaign="state.campaign"
              :scenario="readScenario"
              :options="state.options"
              :unplaced="unplaced.length"
              :locked="reportsLocked"
              @command="encounterCommand"
            />
            <TurnTools
              :encounter="encounter"
              :party="state.campaign.party"
              :locked="reportsLocked"
              :asking="state.prompt?.kind === 'aiCondition' && !encounter.reactions?.length"
              @command="encounterCommand"
              @duel="openDuel"
            />
            <CountersBar :counters="state.campaign.counters" />
            <Message v-for="token in ai.seen.value" :key="token.key" severity="warn" size="small" class="unplaced seen">
              <span>{{ t('table.totemSeen', { who: figureLabel(token.by), token: tokenLabel(token.key) }) }}</span>
              <Button
                :label="t('table.activateTotem', { token: tokenLabel(token.key) })"
                icon="pi pi-bolt"
                size="small"
                :disabled="reportsLocked"
                @click="encounterCommand({ type: 'activateToken', token: token.key })"
              />
            </Message>
            <Message v-if="unplaced.length" severity="info" size="small" class="unplaced">
              {{ t('table.placeAdventurers', { names: unplaced.join(', ') }) }}
            </Message>
            <!-- A figure picked: its sheet takes the tabs' place until closed (Esc) -->
            <TableSelection
              v-if="selected && layout"
              class="selection"
              :selection="selected"
              :layout="layout"
              :encounter="encounter"
              :node="node"
              :cards="cards"
              :locked="reportsLocked"
              :party="state.campaign.party"
              @command="encounterCommand"
              @duel="openDuel"
              @close="selected = null"
            />
            <Tabs v-else-if="!wideBoard" v-model:value="tab" class="tabs">
              <TabList>
                <Tab value="combatants">{{ t('play.tabCombatants') }}</Tab>
                <Tab value="journal">{{ t('play.journal') }}</Tab>
                <Tab value="goals">{{ t('play.tabEncounter') }}</Tab>
              </TabList>
              <TabPanels>
                <TabPanel value="combatants">
                  <CombatantList
                    :encounter="encounter"
                    :cards="cards"
                    :shown="shownFigures"
                    :arrived="arrived"
                    :pieces="pieces.data.value"
                    :selected="selected?.kind === 'figure' ? selected.id : undefined"
                    @select="selected = { kind: 'figure', id: $event }"
                  />
                  <AlliesPanel
                    :encounter="encounter"
                    :party="state.campaign.party"
                    :cards="cards"
                    :selected="selected?.kind === 'figure' ? selected.id : undefined"
                    :locked="reportsLocked"
                    @command="encounterCommand"
                    @select="selected = { kind: 'figure', id: $event }"
                  />
                </TabPanel>
                <TabPanel value="journal">
                  <GameJournal :log="state.log" revertible class="journal" @revert="revertLine = $event" />
                </TabPanel>
                <TabPanel value="goals">
                  <EncounterTrackers
                    :campaign="state.campaign"
                    :encounter="encounter"
                    :node="node"
                    :locked="reportsLocked"
                    @command="encounterCommand"
                  />
                  <EncounterGoals
                    :encounter="encounter"
                    :node="node"
                    :locked="reportsLocked"
                    :campaign="state.campaign"
                    :scenario="readScenario"
                    :options="state.options"
                    @command="encounterCommand"
                  />
                </TabPanel>
              </TabPanels>
            </Tabs>
            <ThumbBar
              v-if="touch"
              class="thumb-bar"
              :prompt="waiting.length ? undefined : shownPrompt"
              :suggested="ai.condition.value ? (ai.condition.value.answer ? 'yes' : 'no') : undefined"
              :started="encounter.round > 0"
              :can-undo="game.data.value.canUndo && !command.isPending.value"
              :blocked="!!state.prompt || !!encounter.reactions?.length || encounter.ended || command.isPending.value"
              :pending="command.isPending.value"
              @undo="command.mutate({ kind: 'undo' })"
              @answer="answer({ option: $event })"
              @next="encounterCommand({ type: 'nextTurn' })"
            />
          </aside>
        </div>
        <DuelDialog
          v-model:open="dueling"
          :game="id"
          :encounter="encounter"
          :node="node"
          :cards="cards"
          :party="state?.campaign.party"
          :from="duel"
          :to="duelTarget"
          :spell="duelSpell"
          :strike="duelStrike"
          :log="state.log"
          :error="commandError"
          :locked="reportsLocked"
          @command="encounterCommand"
        />
      </template>

      <!-- Between encounters: the story -->
      <div v-else class="story">
        <Tabs v-model:value="storyTab" class="tabs">
          <TabList>
            <Tab value="page">{{ t('play.story') }}</Tab>
            <Tab value="journal">{{ t('play.journal') }}</Tab>
          </TabList>
          <TabPanels>
            <TabPanel value="page" class="page-panel">
              <GameJournal :log="page" page class="journal" />
            </TabPanel>
            <TabPanel value="journal" class="page-panel">
              <GameJournal :log="state.log" revertible class="journal" @revert="revertLine = $event" />
            </TabPanel>
          </TabPanels>
        </Tabs>
        <StoryRoundPanel
          v-if="storyRoundNode"
          class="story-panel"
          :campaign="state.campaign"
          :node="storyRoundNode"
          :xp-leniency="state.options?.xpLeniency"
          :busy="command.isPending.value"
          @party="partyCommand"
          @item="itemCommand"
          @shop="inventoryOpen = true"
        />
        <AchievementList
          v-if="encounter && node"
          :node="node"
          :scenario="readScenario"
          :campaign="state.campaign"
          :locked="command.isPending.value"
          @complete="(achievement, adventurer) => encounterCommand({ type: 'achievement', achievement, adventurer })"
        />
        <AbraxisPanel v-if="state.abraxis" :game="state.abraxis" :pending="command.isPending.value" @answer="answer" />
        <PromptPanel
          v-else-if="state.prompt"
          :key="state.log.length"
          :prompt="state.prompt"
          :pending="command.isPending.value"
          @answer="answer"
        />
        <Message v-if="state.status === 'Finished'" severity="success">
          {{ t('play.finished', { ending: endingLabel(state.ending) }) }}
        </Message>
        <EndingPanel
          v-if="state.status === 'Finished'"
          :id="id"
          :fought="fought"
          :company="state.options?.company?.id"
        />
      </div>
    </template>
  </main>
</template>

<style scoped>
.play {
  display: flex;
  flex-direction: column;
  gap: 0.6rem;
  box-sizing: border-box;
  /* The banner of a game (App.vue) and its margin */
  height: calc(100dvh - 3.75rem - 2px);
  padding: 0 1rem 1rem;
}
.center {
  display: grid;
  place-items: center;
  flex: 1;
}
.encounter {
  display: grid;
  grid-template-columns: minmax(0, 1fr) clamp(20rem, 31vw, 28rem);
  gap: 1rem;
  flex: 1;
  min-height: 0;
}
/* The board takes all the room, the turn floats over its right side */
.encounter.wide {
  position: relative;
  grid-template-columns: minmax(0, 1fr);
}
.wide .side {
  position: absolute;
  right: 0.5rem;
  bottom: 0.5rem;
  width: clamp(19rem, 28vw, 25rem);
  max-height: calc(100% - 3.5rem);
  padding: 0.4rem;
  border-radius: var(--p-content-border-radius);
  background: #e6d6b4;
  box-shadow: 0 2px 10px rgb(0 0 0 / 45%);
}
.wide .turn,
.wide .turn:has(.prompt) {
  max-height: none;
}
.thumb-bar {
  position: sticky;
  bottom: 0;
  z-index: 2;
  margin-top: auto;
  padding-top: 0.4rem;
  background: #e6d6b4;
}
.table {
  --board-ground: rgb(60 42 24 / 22%);
  min-height: 0;
}
.contract {
  padding: 0.15rem 0.5rem;
  border-radius: 999px;
  background: var(--p-content-hover-background);
  font-size: 0.8rem;
}
.contract.late {
  background: var(--p-orange-100);
  color: var(--p-orange-800);
}
.side {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  min-height: 0;
  overflow-y: auto;
}
.turn {
  flex: none;
  max-height: 36%;
  padding: 0.75rem;
  border: 1px solid var(--p-content-border-color);
  border-radius: var(--p-content-border-radius);
}
/* A question is read whole */
.turn:has(.prompt) {
  max-height: 62%;
}
/* The notice keeps its height: the column would squash it to a line */
.side :deep(.unplaced) {
  flex: none;
}
.seen :deep(.p-message-text) {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 0.4rem;
}
.side .tabs {
  min-height: 14rem;
}
.tabs {
  flex: 1;
  min-height: 0;
  display: flex;
  flex-direction: column;
}
.tabs :deep(.p-tabpanels) {
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  padding: 0.75rem 0 0;
}
.tabs :deep(.p-tablist-tab-list) {
  background: transparent;
}
.journal {
  height: 100%;
}
.selection {
  flex: 1 0 auto;
}
.story {
  display: flex;
  flex-direction: column;
  gap: 0.75rem;
  flex: 1;
  min-height: 0;
  width: min(64rem, 100%);
  margin: 0 auto;
}
/* The Story Round's panel scrolls on its own: the page of the story keeps room to be read */
.story .tabs {
  min-height: 12rem;
}
.story-panel {
  flex: 0 1 auto;
  min-height: 0;
  max-height: 50%;
  overflow-y: auto;
}
.story .tabs :deep(.p-tabpanels) {
  overflow: hidden;
  display: flex;
  flex-direction: column;
}
/* PrimeVue's panel does not carry this page's scope attribute: reached through :deep */
.story :deep(.page-panel) {
  flex: 1;
  min-height: 0;
  display: flex;
  flex-direction: column;
}
.story .journal {
  flex: 1;
  min-height: 0;
}
/* The story sits on the site's parchment: the tabs and their panel carry no card of their own */
.story .tabs,
.story .tabs :deep(.p-tablist),
.story .tabs :deep(.p-tablist-content),
.story .tabs :deep(.p-tablist-tab-list),
.story .tabs :deep(.p-tab),
.story .tabs :deep(.p-tabpanels) {
  background: transparent;
  border-color: rgb(80 50 25 / 0.25);
}
.story .tabs :deep(.p-tabpanels) {
  padding: 0;
}
.story > :deep(.prompt) {
  background: rgb(246 238 220 / 0.6);
  border-width: 1px;
  border-color: rgb(109 26 26 / 0.4);
}
@media (max-width: 1000px) {
  .play {
    height: auto;
  }
  .encounter {
    grid-template-columns: 1fr;
  }
  /* The page scrolls, not the column: the thumb bar sticks to the bottom of the screen */
  .side {
    overflow: visible;
  }
  .wide .side {
    position: static;
    width: auto;
    max-height: none;
  }
  .table {
    /* Boards are wider than tall: no more height than the width needs. */
    height: min(60vh, 80vw);
  }
  .turn {
    max-height: none;
  }
  .tabs :deep(.p-tabpanels) {
    max-height: 60vh;
  }
}
</style>
