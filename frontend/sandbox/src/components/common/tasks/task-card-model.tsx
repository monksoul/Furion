'use client';

import type { ComponentType, SVGProps } from 'react';
import { AlertTriangle, Ban, CheckCircle2, CircleDashed, CircleHelp, Clock } from 'lucide-react';
import type { TaskStatus } from '@/stores/tasks';

/** 任务状态对应的文案键 */
export type StatusTextKey =
  | 'status.running'
  | 'status.waiting'
  | 'status.success'
  | 'status.pending'
  | 'status.blocked'
  | 'status.accepted'
  | 'status.error'
  | 'status.canceled'
  | 'status.interrupted'
  | 'status.needsAction';

/** 返回任务状态对应的文案键 */
export function statusKey(status: TaskStatus): StatusTextKey {
  switch (status) {
    case 'success':
      return 'status.success';
    case 'pending':
      return 'status.pending';
    case 'blocked':
      return 'status.blocked';
    case 'accepted':
      return 'status.accepted';
    case 'error':
      return 'status.error';
    case 'canceled':
      return 'status.canceled';
    case 'interrupted':
      return 'status.interrupted';
    case 'needs-trust':
    case 'needs-identity':
      return 'status.needsAction';
    case 'waiting':
      return 'status.waiting';
    default:
      return 'status.running';
  }
}

/** 返回任务状态对应的图标组件 */
export function statusIcon(status: TaskStatus): ComponentType<SVGProps<SVGSVGElement>> {
  switch (status) {
    case 'success':
      return CheckCircle2;
    case 'pending':
      return Clock;
    case 'accepted':
      return CircleHelp;
    case 'blocked':
    case 'error':
    case 'interrupted':
      return AlertTriangle;
    case 'canceled':
      return Ban;
    default:
      return CircleDashed;
  }
}
