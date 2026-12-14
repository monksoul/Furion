'use client';

import { useEffect } from 'react';
import { useTablePagination, type TablePlugin } from '@astryxdesign/core/Table';
import { setQueryValue } from '@/lib/query';

/** 服务端分页响应中视图需要的最小字段 */
export interface BufferPagePayload {
  /** 后端返回的当前页 */
  page: number;
  /** 每页条数 */
  pageSize: number;
  /** 总条数 */
  total: number;
}

/** 事件与日志共用的服务端分页信息 */
export interface BufferPaging {
  /** 当前页 */
  currentPage: number;
  /** 每页条数 */
  pageSize: number;
  /** 总条数 */
  total: number;
  /** 是否需要显示分页控件 */
  showPagination: boolean;
  /** 请求页超过最后一页 */
  outOfRange: boolean;
  /** 表格内嵌分页插件 */
  pagination: TablePlugin<Record<string, unknown>>;
  /** 跳到指定页并写入 query */
  goToPage: (next: number) => void;
}

/** 读取服务端分页信息并生成表格分页插件 */
export function useBufferPaging(
  payload: BufferPagePayload | undefined,
  requestedPage: number,
  label: string,
): BufferPaging {
  const pageSize = payload?.pageSize ?? 20;
  const total = payload?.total ?? 0;
  const lastPage = Math.max(1, Math.ceil(total / Math.max(1, pageSize)));
  const reportedPage = payload?.page ?? requestedPage;
  const currentPage = payload === undefined ? requestedPage : Math.min(Math.max(1, reportedPage), lastPage);
  const outOfRange = payload !== undefined && total > 0 && reportedPage > lastPage;
  const goToPage = (next: number): void => setQueryValue('page', next > 1 ? String(next) : null, 'push');
  const pagination = useTablePagination<Record<string, unknown>>({
    page: currentPage,
    onPageChange: goToPage,
    totalItems: total,
    pageSize,
    align: 'end',
    label,
  });
  useEffect(() => {
    if (outOfRange) setQueryValue('page', lastPage > 1 ? String(lastPage) : null, 'replace');
  }, [outOfRange, lastPage]);
  return { currentPage, pageSize, total, showPagination: total > pageSize, outOfRange, pagination, goToPage };
}
