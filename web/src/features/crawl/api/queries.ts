import { useMutation, useQuery, useQueryClient } from '@tanstack/vue-query'
import { computed, toValue, type MaybeRefOrGetter } from 'vue'
import { gameKeys } from '@/features/games'
import { ApiError } from '@/shared/api/http'
import { companiesApi, type CompanyChange } from './companiesApi'
import { officeGmApi } from './officeApi'
import type { CompanyOptions, CompanyRule, CompanyView } from './types'

export const companyKeys = {
  all: ['companies'] as const,
  list: () => [...companyKeys.all, 'list'] as const,
  detail: (id: string) => [...companyKeys.all, 'detail', id] as const,
  ranks: () => [...companyKeys.all, 'ranks'] as const,
}

export function useCompanies() {
  return useQuery({ queryKey: companyKeys.list(), queryFn: ({ signal }) => companiesApi.list(signal) })
}

/** The Ranks the enabled packs offer. */
export function useContractRanks() {
  return useQuery({ queryKey: companyKeys.ranks(), queryFn: ({ signal }) => companiesApi.ranks(signal) })
}

export function useCompany(id: MaybeRefOrGetter<string>) {
  return useQuery({
    queryKey: computed(() => companyKeys.detail(toValue(id))),
    queryFn: ({ signal }) => companiesApi.get(toValue(id), signal),
  })
}

/** Every change of a company answers with its new view. */
function useCompanyChange<T>(change: (input: T) => Promise<CompanyView>) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: change,
    onSuccess: (view) => {
      client.setQueryData(companyKeys.detail(view.company.id), view)
      void client.invalidateQueries({ queryKey: companyKeys.list() })
    },
  })
}

export function useCreateCompany() {
  return useCompanyChange((input: { name: string; rule: CompanyRule; startRank: number; options?: CompanyOptions }) =>
    companiesApi.create(input.name, input.rule, input.startRank, input.options),
  )
}

export function useImportCompany() {
  return useCompanyChange((file: unknown) => companiesApi.import(file))
}

export function useUpdateCompany(id: MaybeRefOrGetter<string>) {
  return useCompanyChange((change: CompanyChange) =>
    companiesApi.update(toValue(id), change),
  )
}

export function useRedrawContracts(id: MaybeRefOrGetter<string>) {
  return useCompanyChange(() => companiesApi.redraw(toValue(id)))
}

export function useLaunchContract(id: MaybeRefOrGetter<string>) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (scenario: string) => companiesApi.launch(toValue(id), scenario),
    onSuccess: ({ company, game }) => {
      client.setQueryData(companyKeys.detail(company.company.id), company)
      client.setQueryData(gameKeys.detail(game.id), game)
      void client.invalidateQueries({ queryKey: companyKeys.list() })
      void client.invalidateQueries({ queryKey: gameKeys.list() })
    },
  })
}

export function useDeleteCompany() {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (id: string) => companiesApi.remove(id),
    onSuccess: () => void client.invalidateQueries({ queryKey: companyKeys.all }),
  })
}

/** The office room of a company (C8), read again every few seconds for the votes; null when none was opened. */
export function useOfficeRoom(id: MaybeRefOrGetter<string>) {
  return useQuery({
    queryKey: computed(() => [...companyKeys.detail(toValue(id)), 'room']),
    queryFn: async ({ signal }) => {
      try {
        return await officeGmApi.get(toValue(id), signal)
      } catch (e) {
        if (e instanceof ApiError && e.status === 404) return null
        throw e
      }
    },
    refetchInterval: 3000,
  })
}

export function useOfficeRoomChange(id: MaybeRefOrGetter<string>) {
  const client = useQueryClient()
  return useMutation({
    mutationFn: (open: boolean) => (open ? officeGmApi.open(toValue(id)) : officeGmApi.close(toValue(id))),
    onSuccess: (room) => client.setQueryData([...companyKeys.detail(toValue(id)), 'room'], room),
  })
}
