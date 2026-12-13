# @furion/plugin-sdk

面向 Furion 进程内插件前端的框架无关上下文桥。

管理台通过同源 iframe 打开插件时，SDK 负责把当前会话的 access token、语言和主题传给插件；插件不需要再登录一次，也不需要读取管理台的 `localStorage`。

## 安装

```bash
pnpm add @furion/plugin-sdk
```

原生 HTML 可以直接使用包内的浏览器构建：

```html
<script src="https://unpkg.com/@furion/plugin-sdk/dist/furion-plugin-sdk.js"></script>
<script>
  const context = FurionPluginSDK.createPluginContext();
  context.fetchWithAuth('api/orders').then((response) => response.json());
</script>
```

## 快速开始

```ts
import { createPluginContext } from '@furion/plugin-sdk';

const context = createPluginContext();

const snapshot = context.getSnapshot();
console.log(snapshot.locale, snapshot.theme, snapshot.auth?.user);

const response = await context.fetchWithAuth('api/orders');
const data = await response.json();

const unsubscribe = context.subscribe((next) => {
  document.documentElement.lang = next.locale;
  document.documentElement.dataset.theme = next.theme;
});

context.dispose();
```

`fetchWithAuth` 自动附加 `Authorization: Bearer`，401 时向管理台请求一次续期，然后重试一次。

## React

```tsx
import { useEffect, useMemo, useSyncExternalStore } from 'react';
import { createPluginContext } from '@furion/plugin-sdk';

export function useFurionContext() {
  const context = useMemo(() => createPluginContext(), []);
  const snapshot = useSyncExternalStore(context.subscribe, context.getSnapshot, context.getSnapshot);

  useEffect(() => () => context.dispose(), [context]);

  return { context, snapshot };
}
```

```tsx
const { context, snapshot } = useFurionContext();

const orders = await context.fetchWithAuth('api/orders').then((response) => response.json());
```

## Vue

```ts
import { onUnmounted, shallowRef } from 'vue';
import { createPluginContext } from '@furion/plugin-sdk';

const context = createPluginContext();
const snapshot = shallowRef(context.getSnapshot());
const unsubscribe = context.subscribe((next) => {
  snapshot.value = next;
});

onUnmounted(() => {
  unsubscribe();
  context.dispose();
});
```

## Angular

```ts
import { Injectable, OnDestroy } from '@angular/core';
import { BehaviorSubject } from 'rxjs';
import { createPluginContext, type FurionPluginContext, type FurionPluginSnapshot } from '@furion/plugin-sdk';

@Injectable({ providedIn: 'root' })
export class FurionContextService implements OnDestroy {
  readonly context: FurionPluginContext = createPluginContext();
  readonly snapshot = new BehaviorSubject<FurionPluginSnapshot>(this.context.getSnapshot());
  private readonly unsubscribe = this.context.subscribe((next) => this.snapshot.next(next));

  ngOnDestroy(): void {
    this.unsubscribe();
    this.context.dispose();
  }
}
```

## 原生 HTML / JavaScript

```html
<script src="./furion-plugin-sdk.js"></script>
<script>
  const context = FurionPluginSDK.createPluginContext();

  context.subscribe((snapshot) => {
    document.documentElement.lang = snapshot.locale;
    document.documentElement.dataset.theme = snapshot.theme;
  });

  context
    .fetchWithAuth('api/orders')
    .then((response) => response.json())
    .then((data) => console.log(data));
</script>
```

`furion-plugin-sdk.js` 可以复制到插件资源目录，也可以从 npm CDN 加载。插件打包时按自己的 CSP 和离线策略选择。

## 上下文

```ts
interface FurionPluginSnapshot {
  auth: {
    accessToken: string;
    expiresAt: string;
    user: {
      username: string;
      displayName: string;
      roles: string[];
    };
  } | null;
  locale: string;
  theme: 'light' | 'dark' | 'system';
}
```

- `locale` 是管理台当前界面语言，例如 `zh-CN`、`en`。
- `theme` 是管理台当前主题偏好，不一定是解析后的明暗值；`system` 需要插件自己用 `prefers-color-scheme` 解析。
- `auth` 可能为 `null`：独立打开、未登录、会话失效时都不要伪造登录态。

## API

### `createPluginContext(options?)`

- `options.window`：测试或特殊宿主使用，默认当前 `window`。
- `options.timeoutMs`：握手超时，默认 `3000`。

返回 `FurionPluginContext`：

| 成员 | 说明 |
| --- | --- |
| `isEmbedded` | 是否在同源 iframe 中 |
| `getSnapshot()` | 当前上下文 |
| `subscribe(listener)` | 订阅上下文变化，返回取消函数 |
| `ready()` | 等待首次宿主上下文 |
| `getAccessToken()` | 读取 access token，必要时续期 |
| `refreshAccessToken()` | 强制续期 |
| `getUser()` / `getLocale()` / `getTheme()` | 读取单项 |
| `fetchWithAuth(input, init?)` | 带 Bearer 与 401 重试的 fetch |
| `dispose()` | 移除消息监听 |

### `createHostBridge(options)`

管理台或宿主壳使用：

```ts
import { createHostBridge } from '@furion/plugin-sdk';

const bridge = createHostBridge({
  targetWindow: () => iframe.contentWindow,
  getContext: () => ({
    auth: currentAuth,
    locale: 'zh-CN',
    theme: 'system',
  }),
  refreshAuth: async () => currentAuth,
});

bridge.publish();
// 会话失效时
bridge.expire('rejected');
// 卸载 iframe 时
bridge.dispose();
```

- 只接受同源、且 `event.source` 等于目标 iframe 的消息；
- `publish()` 用于登录态、语言或主题变化后推送最新上下文；
- `refreshAuth()` 返回 `null` 表示会话已失效；
- 宿主不需要把 refresh token 传给 SDK。

## 同源与安全

- SDK 只对**同源 iframe**生效；外部 URL 应用不会收到管理台 token。
- 桥只传 access token，不传 refresh token。
- access token 具有当前管理台用户的权限，只应对可信的同源插件使用；不可信插件应使用独立的 scoped token 或 Cookie 方案。
- 插件前端不要把 token 写入 `localStorage`、URL、日志或错误上报。
- 独立打开的插件页面没有宿主桥，应提示从管理台打开或走宿主登录流程。

## 构建与发布

```bash
pnpm install
pnpm build
npm publish --access public
```

构建产物：

- `dist/index.js`：ESM
- `dist/index.cjs`：CommonJS
- `dist/furion-plugin-sdk.js`：浏览器全局构建，暴露 `FurionPluginSDK`
- `dist/index.d.ts`：类型声明

发布前用 `npm pack --dry-run` 检查包内容。
