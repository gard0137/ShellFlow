import { build } from 'esbuild'
import { createHash } from 'node:crypto'
import { mkdirSync, writeFileSync } from 'node:fs'
import { resources, read } from './resources.mjs'

const { outputFiles, metafile } = await build({
  entryPoints: ['app.js'],
  bundle: true,
  write: false,
  minify: true,
  format: 'iife',
  target: 'es2022',
  metafile: true,
  define: { SHELLFLOW_RESOURCES: JSON.stringify(resources) },
})
const packages = new Set(
  Object.keys(metafile.inputs)
    .map((path) => path.match(/^node_modules\/((?:@[^/]+\/)?[^/]+)/)?.[1])
    .filter(Boolean),
)
const licenses = [...packages].sort().map((pkg) => pkg + '\n' + read('node_modules/' + pkg + '/LICENSE'))
const bundle = outputFiles[0].text.replace(/<\/script/gi, '<\\/script')
const digest = createHash('sha256').update(bundle).digest('base64')
const html = read('index.html')
  .replace('BUNDLE_DIGEST', digest)
  .replace('/* THEME */', () => read('style.css'))
  .replace('/* BUNDLE */', () => bundle)
  .replace(
    '<!-- LICENSES -->',
    () => '<!--\n' + [read('../LICENSE'), ...licenses].join('\n').replaceAll('-->', '-- >') + '\n-->',
  )
mkdirSync('dist', { recursive: true })
writeFileSync('dist/index.html', html)
console.log('Built standalone dist/index.html (' + Math.round(Buffer.byteLength(html) / 1024) + ' KB)')
