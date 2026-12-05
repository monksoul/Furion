/** 查询视图解析结果 */
export interface QueryViewResult<T extends string> {
  /** 解析后的视图 */
  view: T;
  /** 地址视图值未知 */
  unknown: boolean;
}

/** 从查询串读取工作区视图 */
export function readQueryView<T extends string>(
  raw: string | null,
  views: readonly T[],
  fallback: T,
): QueryViewResult<T> {
  if (raw === null || raw.length === 0) return { view: fallback, unknown: false };
  return (views as readonly string[]).includes(raw)
    ? { view: raw as T, unknown: false }
    : { view: fallback, unknown: true };
}
