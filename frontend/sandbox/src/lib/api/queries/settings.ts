'use client';

import useSWR, { type SWRResponse } from 'swr';
import { apiKeys } from '@/lib/api/keys';
import { EVENT_CAPTURE_KEY } from '@/lib/constants';
import { ApiError } from '@/lib/errors';
import { SettingsSchema, type Settings } from '@/lib/api/schemas';
import { read } from './read';

/** 运行时配置读取选项 */
export interface SettingsReadOptions {
  /** 是否发请求 */
  enabled?: boolean;
  /** 只读取指定节 */
  section?: string | null;
}

/** 运行时配置 */
export function useSettings(options: SettingsReadOptions = {}): SWRResponse<Settings, ApiError> {
  const enabled = options.enabled ?? true;
  const section = options.section ?? null;
  const key = enabled ? (section === null ? apiKeys.settings : apiKeys.settingsFor(section)) : null;
  return useSWR(key, (path: string) => read(SettingsSchema, path), {
    keepPreviousData: true,
  });
}

/** 事件采集是否开启 */
export function useEventCaptureEnabled(
  payload: boolean | null | undefined,
  canInspectSettings: boolean,
): boolean | null {
  const settings = useSettings({ enabled: canInspectSettings && payload === undefined });
  if (payload !== undefined && payload !== null) return payload;
  const entry = settings.data?.entries.find((candidate) => candidate.key === EVENT_CAPTURE_KEY);
  if (entry === undefined || entry.value === null) return null;
  return entry.value.trim().toLowerCase() !== 'false';
}
