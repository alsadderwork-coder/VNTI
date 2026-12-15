<script lang="ts" module>
	import type { RichNode } from './content-languages.js';
</script>

<script lang="ts">
	import { safeHref } from './content-languages.js';
	import { cn } from './utils.js';

	/**
	 * Renders service content (ADR-040) from its document tree. Markup comes only from the closed set below and text
	 * is always escaped, so nothing a publisher writes can run in the reader's browser. Unknown elements are skipped.
	 */
	let { doc, class: className, lang, dir }: { doc: RichNode | null | undefined; class?: string; lang?: string; dir?: 'ltr' | 'rtl' } = $props();
	const align = (n: RichNode) => {
		const a = n.attrs?.textAlign;
		return a === 'center' || a === 'right' || a === 'justify' || a === 'left' ? `text-align:${a}` : undefined;
	};
</script>

{#snippet inline(nodes: RichNode[] | undefined)}
	{#each nodes ?? [] as n, i (i)}
		{#if n.type === 'hardBreak'}<br />{:else if n.type === 'text'}{@render marked(n, 0)}{/if}
	{/each}
{/snippet}

{#snippet marked(n: RichNode, index: number)}
	{@const m = n.marks?.[index]}
	{#if !m}{n.text ?? ''}
	{:else if m.type === 'bold'}<strong>{@render marked(n, index + 1)}</strong>
	{:else if m.type === 'italic'}<em>{@render marked(n, index + 1)}</em>
	{:else if m.type === 'underline'}<u>{@render marked(n, index + 1)}</u>
	{:else if m.type === 'strike'}<s>{@render marked(n, index + 1)}</s>
	{:else if m.type === 'link' && safeHref(m.attrs?.href)}<a href={safeHref(m.attrs?.href)} target="_blank" rel="noopener noreferrer nofollow" class="font-medium text-primary underline underline-offset-4">{@render marked(n, index + 1)}</a>
	{:else}{@render marked(n, index + 1)}{/if}
{/snippet}

{#snippet blocks(nodes: RichNode[] | undefined)}
	{#each nodes ?? [] as n, i (i)}
		{#if n.type === 'paragraph'}<p style={align(n)}>{@render inline(n.content)}</p>
		{:else if n.type === 'heading'}
			{@const level = Number(n.attrs?.level)}
			{#if level === 2}<h2 style={align(n)}>{@render inline(n.content)}</h2>
			{:else if level === 3}<h3 style={align(n)}>{@render inline(n.content)}</h3>
			{:else}<h4 style={align(n)}>{@render inline(n.content)}</h4>{/if}
		{:else if n.type === 'bulletList'}<ul>{@render blocks(n.content)}</ul>
		{:else if n.type === 'orderedList'}<ol start={Number(n.attrs?.start) || 1}>{@render blocks(n.content)}</ol>
		{:else if n.type === 'listItem'}<li>{@render blocks(n.content)}</li>
		{:else if n.type === 'blockquote'}<blockquote>{@render blocks(n.content)}</blockquote>
		{:else if n.type === 'horizontalRule'}<hr />{/if}
	{/each}
{/snippet}

<div class={cn('rich-text', className)} {lang} {dir}>{@render blocks(doc?.type === 'doc' ? doc.content : [])}</div>
