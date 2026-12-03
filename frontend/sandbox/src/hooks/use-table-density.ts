'use client';

import { usePreferences, type Density } from '@/stores/preferences';

/** 数据表格密度 */
export function useTableDensity(): Density {
  return usePreferences((state) => state.density);
}
