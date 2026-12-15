import { watchEffect } from 'vue'
import { storeToRefs } from 'pinia'
import { useDisciplines, useItems, useItemUpgrades } from '@/features/catalog'
import { useBoardPieces } from '@/features/table'
import { familyName, nameFigures, tokenName } from '@/shared/lib/figureNames'
import { pick } from '@/shared/lib/localized'
import { usePreferences } from '@/shared/lib/preferences'

/** Items, Item Upgrades, Disciplines, tokens and families by their names, for the journal and the board (contentLabel). */
export function useContentNames() {
  const { language } = storeToRefs(usePreferences())
  const lists = [useItems(), useItemUpgrades(), useDisciplines()]
  const pieces = useBoardPieces()
  watchEffect(() => {
    const read = language.value
    const known = pieces.data.value
    nameFigures([
      ...lists.flatMap((list) => (list.data.value ?? []).map((card) => [card.id, pick(card.name, read)] as const)),
      ...Object.entries(known?.tokens ?? {}).map(([type, token]) => [tokenName(type), pick(token.name, read)] as const),
      ...Object.entries(known?.families ?? {}).map(
        ([id, family]) => [familyName(id), pick(family.name, read)] as const,
      ),
    ])
  })
}
