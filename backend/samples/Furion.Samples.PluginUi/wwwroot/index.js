// 样例插件前端：手写 ES 模块，不引入框架与构建器。
// 它是一个独立静态页面，由大脑按 <前缀>/{插件标识}/ 托管。
// 页面只读自己的资源与 API，不依赖宿主壳、context 或任何前端运行时。

const assetLine = document.querySelector('#asset');

try {
  const response = await fetch('./plugin-ui.json');
  if (!response.ok) {
    throw new Error('HTTP ' + response.status);
  }

  const data = await response.json();
  assetLine.textContent = 'asset: ' + String(data.message);
  assetLine.dataset.state = 'loaded';
} catch {
  assetLine.textContent = 'asset: failed';
  assetLine.dataset.state = 'failed';
}
