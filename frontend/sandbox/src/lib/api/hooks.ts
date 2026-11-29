'use client';

/** 管理面查询 hooks 的唯一入口；实现按领域拆在 ./queries 下。 */
export { apiKeys } from '@/lib/api/keys';
export {
  clearPluginHealth,
  refreshAttentionSurfaces,
  refreshHealthSurfaces,
  refreshPluginSurfaces
} from '@/lib/api/invalidation';
export {
  useApproveAuthorMutation,
  useChangePassword,
  useLifecycleMutation,
  useRevokeAuthorMutation,
  useSettingsMutation
} from '@/lib/api/mutations';
export { useAuthProviders, useBootstrap } from './queries/bootstrap';
export { useHostHealth, usePluginHealth, usePluginHealthList } from './queries/health';
export { useDiscovery, useEvents, useLogs, useMetrics } from './queries/observability';
export {
  isCleanupDeadLettersUnavailable,
  useAudits,
  useCleanupDeadLetters,
  usePendingCleanup,
  usePendingRestarts,
  usePluginDetail,
  usePlugins,
  useResidue,
  useTrustedAuthors
} from './queries/plugins';
export { fetchSessionAccount } from './queries/session';
export { useEventCaptureEnabled, useSettings, type SettingsReadOptions } from './queries/settings';
