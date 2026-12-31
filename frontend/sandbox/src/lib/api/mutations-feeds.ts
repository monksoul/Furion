'use client';

import useSWRMutation from 'swr/mutation';
import { apiKeys } from '@/lib/api/keys';
import { apiRequest } from '@/lib/api/client';
import type { FeedSource } from '@/lib/api/schemas';

/** 添加插件包源 */
export function useAddFeedSourceMutation() {
  return useSWRMutation(
    apiKeys.feedSources,
    (_key, { arg }: { arg: { name: string; location: string; enabled: boolean } }) =>
      apiRequest<FeedSource>('plugins/sources', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify(arg),
      }),
  );
}

/** 更新插件包源 */
export function useUpdateFeedSourceMutation() {
  return useSWRMutation(
    apiKeys.feedSources,
    (_key, { arg }: { arg: { id: string; name: string; location: string; enabled: boolean } }) =>
      apiRequest<FeedSource>('plugins/sources/' + encodeURIComponent(arg.id), {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ name: arg.name, location: arg.location, enabled: arg.enabled }),
      }),
  );
}

/** 移除插件包源 */
export function useRemoveFeedSourceMutation() {
  return useSWRMutation(apiKeys.feedSources, (_key, { arg }: { arg: { id: string } }) =>
    apiRequest<void>('plugins/sources/' + encodeURIComponent(arg.id), { method: 'DELETE' }),
  );
}
