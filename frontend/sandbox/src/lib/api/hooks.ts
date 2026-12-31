'use client';

/** 管理面查询 hooks */
export { apiKeys } from '@/lib/api/keys';
export {
  clearPluginHealth,
  refreshAttentionSurfaces,
  refreshHealthSurfaces,
  refreshPluginSurfaces,
} from '@/lib/api/invalidation';
export {
  useAppSettingsMutation,
  useApproveAuthorMutation,
  useFrontendScriptsMutation,
  useChangePassword,
  useCollectGarbageMutation,
  useLifecycleMutation,
  usePluginConfigurationMutation,
  useRevokeAuthorMutation,
  useSettingsMutation,
  useUpdateProfile,
} from '@/lib/api/mutations';
export { useAuthProviders, useBootstrap } from './queries/bootstrap';
export { initializeSetup, useFirstSetupStatus, useSetupStatus } from './queries/setup';
export { useHostHealth, usePluginHealth, usePluginHealthList } from './queries/health';
export { useComposition, useHostMonitor } from './queries/host-monitor';
export { useDiscovery, useEvents, useLogs, useMetrics, useWatchdog } from './queries/observability';
export {
  isCleanupDeadLettersUnavailable,
  useAudits,
  useCleanupDeadLetters,
  usePendingCleanup,
  usePendingRestarts,
  usePluginDetail,
  usePluginManifest,
  usePluginProcess,
  usePlugins,
  useResidue,
  useTrustedAuthors,
} from './queries/plugins';
export { fetchSessionAccount } from './queries/session';
export { useAppSettings } from './queries/app-settings';
export { useFrontendScripts } from './queries/frontend-scripts';
export { useAccessMutation, type AccessMutationInput } from '@/lib/api/mutations-access';
export {
  useAddFeedSourceMutation,
  useRemoveFeedSourceMutation,
  useUpdateFeedSourceMutation,
} from '@/lib/api/mutations-feeds';
export { useFeedSearch, useFeedSources } from './queries/feeds';
export {
  useAccessPermissions,
  useAccessRolePermissions,
  useAccessRoles,
  useAccessStatus,
  useAccessUserRoles,
  useAccessUsers,
} from './queries/access';
export { usePluginConfiguration } from './queries/plugin-configuration';
export { useEventCaptureEnabled, useSettings, type SettingsReadOptions } from './queries/settings';
