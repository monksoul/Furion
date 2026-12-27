import crypto from 'node:crypto';
import fs from 'node:fs';
import path from 'node:path';

const out = path.resolve('out');
if (!fs.existsSync(out)) {
  console.error('POSTBUILD_FAIL: out/ is missing; run next build first.');
  process.exit(1);
}

const indexPath = path.join(out, 'index.html');
if (!fs.existsSync(indexPath)) {
  console.error('POSTBUILD_FAIL: out/index.html is missing.');
  process.exit(1);
}

const violations = [];
let cspPages = 0;
let basePages = 0;
function addContentSecurityPolicy(fullPath, html) {
  const hashes = new Set();
  const inlineScript = /<script\b(?![^>]*\bsrc=)[^>]*>([\s\S]*?)<\/script>/gi;
  let match;
  while ((match = inlineScript.exec(html)) !== null) {
    if (match[1].trim().length === 0) continue;
    hashes.add("'sha256-" + crypto.createHash('sha256').update(match[1], 'utf8').digest('base64') + "'");
  }

  if (hashes.size === 0) return html;
  if (/<meta[^>]+http-equiv=["']Content-Security-Policy["']/i.test(html)) return html;

  const policy =
    "default-src 'self'; script-src 'self' " +
    [...hashes].join(' ') +
    "; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:;" +
    " font-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'self'";
  const meta = '<meta http-equiv="Content-Security-Policy" content="' + policy.replaceAll('"', '&quot;') + '">';
  if (!/<head[^>]*>/i.test(html)) {
    violations.push('HTML page has inline scripts but no head: ' + path.relative(out, fullPath));
    return html;
  }

  cspPages++;
  return html.replace(/<head([^>]*)>/i, '<head$1>' + meta);
}

function injectBaseTag(html) {
  const body = html.replace(/<base\b[^>]*>/gi, '');
  return body.replace(/<head\b[^>]*>/i, (head) => `${head}<base href="/">`);
}

function walk(directory) {
  for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
    const full = path.join(directory, entry.name);
    if (entry.isDirectory()) {
      walk(full);
      continue;
    }
    if (entry.name.endsWith('.map')) {
      violations.push('source map emitted: ' + path.relative(out, full));
      continue;
    }
    if (!entry.name.endsWith('.html')) continue;
    let html = fs.readFileSync(full, 'utf8');
    if (html.includes('"/_next/')) {
      violations.push('absolute /_next/ asset reference: ' + path.relative(out, full));
    }
    if (html.includes("'/_next/")) {
      violations.push('absolute /_next/ asset reference: ' + path.relative(out, full));
    }
    if (/["']\.\.\/[^"']*_next\//.test(html)) {
      violations.push('parent-relative _next asset reference escapes the plugin base: ' + path.relative(out, full));
    }
    const withCsp = addContentSecurityPolicy(full, html);
    const withBase = injectBaseTag(withCsp);
    const base = /<base\b[^>]*\bhref=["']\/["'][^>]*>/i.exec(withBase);
    const firstAsset = /<(?:link|script|img)\b/i.exec(withBase);
    if (!base || (firstAsset && base.index > firstAsset.index)) {
      violations.push('missing or misplaced base tag: ' + path.relative(out, full));
    } else if (withBase !== html) {
      basePages++;
    }
    if (withBase !== html) {
      fs.writeFileSync(full, withBase);
    }
  }
}
walk(out);

function fixThemeFontUrls() {
  const cssDir = path.join(out, '_next', 'static', 'css');
  if (!fs.existsSync(cssDir)) return 0;
  let fixedFiles = 0;
  for (const entry of fs.readdirSync(cssDir)) {
    if (!entry.endsWith('.css')) continue;
    const full = path.join(cssDir, entry);
    const css = fs.readFileSync(full, 'utf8');
    const next = css
      .replaceAll('url(../../_next/static/media/', 'url(../media/')
      .replaceAll('url(./_next/static/media/', 'url(../media/')
      .replaceAll('url(_next/static/media/', 'url(../media/')
      .replaceAll('url(/_next/static/media/', 'url(../media/');
    if (next !== css) {
      fs.writeFileSync(full, next);
      fixedFiles++;
    }
    if (next.includes('_next/_next/')) {
      violations.push('double _next asset reference: ' + path.relative(out, full));
    }
  }
  return fixedFiles;
}

const fixedFontFiles = fixThemeFontUrls();

if (violations.length > 0) {
  console.error('POSTBUILD_FAIL: ' + violations.length + ' prefix-safety violation(s).');
  for (const violation of violations.slice(0, 20)) console.error('  ' + violation);
  process.exit(1);
}
console.log('POSTBUILD_CSP_OK pages=' + cspPages);
console.log('POSTBUILD_BASE_OK pages=' + basePages);
console.log('POSTBUILD_FONTS_OK files=' + fixedFontFiles);
console.log('POSTBUILD_OK static export is prefix-relative');
