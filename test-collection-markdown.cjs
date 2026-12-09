'use strict';
const fs=require('node:fs'),vm=require('node:vm'),assert=require('node:assert/strict');
const markup=vm.runInNewContext(fs.readFileSync(require('node:path').join(__dirname,'ui','collection-markdown.js'),'utf8')+'\nCollectionMarkdown.markup');
assert.match(markup('# Main heading\n\n- **One**\n- [Two](https://www.nexusmods.com/skyrimspecialedition/mods/123)'),/<h3>Main heading<\/h3><ul><li><strong>One<\/strong><\/li><li><a href="https:\/\/www.nexusmods.com\/skyrimspecialedition\/mods\/123">Two<\/a><\/li><\/ul>/);
assert.match(markup('A <img onerror=alert(1)> [B](javascript:alert(2))'),/&lt;img onerror=alert\(1\)&gt; \[B\]\(javascript:alert\(2\)\)/);
assert.doesNotMatch(markup('[B](javascript:alert(2))'),/<a/);
assert.match(markup('![A](https://media.nexusmods.com/screenshot.png?x=1&y=2)'),/src="https:\/\/media\.nexusmods\.com\/screenshot\.png\?x=1&amp;y=2"/);
console.log('Collection Markdown headings, lists, links, screenshots, and untrusted text passed.');
