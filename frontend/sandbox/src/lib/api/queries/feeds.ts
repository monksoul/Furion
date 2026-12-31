'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { FeedPackageListSchema, FeedSourceListSchema, type FeedPackage, type FeedSource } from '@/lib/api/schemas';
import type { ApiError } from '@/lib/errors';
import { read } from './read';

/** 插件包源清单 */
export function useFeedSources(): SWRResponse<FeedSource[], ApiError> {
  return useSWR(apiKeys.feedSources, (path: string) => read(FeedSourceListSchema, path));
}

/** 搜索结果所属源 */
const searchSourceOwners = new WeakMap<FeedPackage[], string | null>();

/** 插件包源搜索结果 */
export function useFeedSearch(
  q: string,
  sourceId: string | null,
  enabled: boolean,
): SWRResponse<FeedPackage[], ApiError> {
  const key = enabled ? apiKeys.feedSearch(q, sourceId) : null;
  const response = useSWR(
    key,
    async (path: string) => {
      const items = await read(FeedPackageListSchema, path);
      searchSourceOwners.set(items, sourceId);
      return items;
    },
    { keepPreviousData: true, shouldRetryOnError: false },
  );
  const raw = response.data;
  const data =
    response.error == null && raw !== undefined && searchSourceOwners.get(raw) === sourceId ? raw : undefined;
  const isLoading = response.isLoading || (key !== null && response.error == null && data === undefined);
  return { ...response, data, isLoading };
}
