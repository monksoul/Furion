import type { FurionHostContext } from './types.js';

/** 插件上下文频道 */
export const PLUGIN_CONTEXT_CHANNEL = 'furion:plugin-context';

/** 插件上下文协议版本 */
export const PLUGIN_CONTEXT_VERSION = 1;

/** 插件发给宿主的消息 */
export type PluginContextRequest =
  | {
      /** 频道 */
      channel: typeof PLUGIN_CONTEXT_CHANNEL;
      /** 协议版本 */
      version: typeof PLUGIN_CONTEXT_VERSION;
      /** 请求上下文 */
      action: 'ready';
    }
  | {
      /** 频道 */
      channel: typeof PLUGIN_CONTEXT_CHANNEL;
      /** 协议版本 */
      version: typeof PLUGIN_CONTEXT_VERSION;
      /** 续期认证 */
      action: 'refresh';
      /** 请求标识 */
      requestId: string;
    };

/** 宿主发给插件的消息 */
export type PluginContextResponse =
  | {
      /** 频道 */
      channel: typeof PLUGIN_CONTEXT_CHANNEL;
      /** 协议版本 */
      version: typeof PLUGIN_CONTEXT_VERSION;
      /** 上下文 */
      action: 'context';
      /** 请求标识 */
      requestId?: string;
      /** 上下文 */
      context: FurionHostContext;
    }
  | {
      /** 频道 */
      channel: typeof PLUGIN_CONTEXT_CHANNEL;
      /** 协议版本 */
      version: typeof PLUGIN_CONTEXT_VERSION;
      /** 会话失效 */
      action: 'expired';
      /** 请求标识 */
      requestId?: string;
      /** 原因 */
      reason: 'not-authenticated' | 'rejected' | 'unavailable';
    };

/** 判断插件请求 */
export function isPluginContextRequest(value: unknown): value is PluginContextRequest {
  if (!isRecord(value)) return false;
  if (value.channel !== PLUGIN_CONTEXT_CHANNEL || value.version !== PLUGIN_CONTEXT_VERSION) return false;
  if (value.action === 'ready') return true;
  return value.action === 'refresh' && typeof value.requestId === 'string' && value.requestId.length > 0;
}

/** 判断宿主响应 */
export function isPluginContextResponse(value: unknown): value is PluginContextResponse {
  if (!isRecord(value)) return false;
  if (value.channel !== PLUGIN_CONTEXT_CHANNEL || value.version !== PLUGIN_CONTEXT_VERSION) return false;
  if (value.action === 'context') return isRecord(value.context);
  return (
    value.action === 'expired' &&
    (value.reason === 'not-authenticated' || value.reason === 'rejected' || value.reason === 'unavailable')
  );
}

/** 判断对象记录 */
function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}
