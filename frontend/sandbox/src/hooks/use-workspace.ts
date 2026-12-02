'use client';

import { useLocation } from '@/lib/location';
import { WORKSPACES, type Workspace } from '@/lib/constants';

/** 当前工作区；路径不是已知工作区时为 null */
export function useSelectedWorkspace(locale: string): Workspace | null {
  const location = useLocation();
  const path = location.split('?')[0] ?? '';
  const segments = path.split('/').filter((segment) => segment.length > 0);
  const localeIndex = segments.lastIndexOf(locale);
  if (localeIndex < 0) return null;
  const candidate = segments[localeIndex + 1];
  return candidate !== undefined && (WORKSPACES as readonly string[]).includes(candidate)
    ? (candidate as Workspace)
    : null;
}
