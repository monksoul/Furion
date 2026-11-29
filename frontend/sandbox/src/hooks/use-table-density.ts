'use client';

import { usePreferences, type Density } from '@/stores/preferences';

/**
 * 数据表格密度
 *
 * 取账户偏好里的表格密度，三个档位与 Table 的 density 取值一致。
 *
 * @returns 当前表格密度
 */
export function useTableDensity(): Density {
  return usePreferences((state) => state.density);
}
