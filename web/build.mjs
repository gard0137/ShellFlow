import { build } from 'esbuild'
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
const html = read('index.html')
  .replace('/* THEME */', () => read('style.css'))
  .replace('/* BUNDLE */', () => outputFiles[0].text.replace(/<\/script/gi, '<\\/script'))
  .replace(
    '<!-- LICENSES -->',
    () => '<!--\n' + [read('../LICENSE'), ...licenses].join('\n').replaceAll('-->', '-- >') + '\n-->',
  )
mkdirSync('dist', { recursive: true })
writeFileSync('dist/index.html', html)
console.log('Built standalone dist/index.html (' + Math.round(Buffer.byteLength(html) / 1024) + ' KB)')
