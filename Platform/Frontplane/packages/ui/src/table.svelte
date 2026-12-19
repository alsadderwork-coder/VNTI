<script lang="ts" module>
	export interface Column {
		label: string;
		/** Numbers and amounts line up at the end of the cell; give the cells the class "end" too. */
		end?: boolean;
		/** Column of buttons: its name is read out but not shown. Give the cells the class "actions". */
		actions?: boolean;
		/** OP item 5: a sortable column links to its sorted list; `sorted` marks the current order. */
		href?: string;
		sorted?: 'asc' | 'desc' | null;
	}

	/** A CSS string. Column names come from translations, but quotes and line breaks in them must not end it. */
	const css = (text: string) => `"${text.replace(/[\\"]/g, '\\$&').replace(/[\r\n]+/g, ' ')}"`;
</script>

<script lang="ts">
	import type { Snippet } from 'svelte';
	import { cn } from './utils.js';

	/**
	 * The one table of the portals (ADR-046): grey heading band, striped rows and even padding, scrolling inside
	 * its own frame. On a phone each row becomes a card and every cell shows its column name, without scripts.
	 * The caller writes plain rows; `stack={false}` keeps the table form on phones too.
	 */
	let {
		columns,
		caption,
		stack = true,
		framed = true,
		class: className,
		children,
		footer
	}: { columns: (string | Column)[]; caption?: string; stack?: boolean; framed?: boolean; class?: string; children: Snippet; footer?: Snippet } = $props();

	const list = $derived(columns.map((c) => (typeof c === 'string' ? { label: c } : c) as Column));
	const names = $derived(list.map((c, i) => `--c${i + 1}:${css(c.label)}`).join(';'));
</script>

<div class={cn('data-table', framed && 'rounded-xl border bg-card', className)}>
	<table class={stack ? 'data-table-stack' : undefined} style={stack ? names : undefined}>
		{#if caption}<caption class="sr-only">{caption}</caption>{/if}
		<thead>
			<tr>{#each list as c, i (i)}<th scope="col" class:end={c.end} aria-sort={c.sorted === 'asc' ? 'ascending' : c.sorted === 'desc' ? 'descending' : undefined}>{#if c.actions}<span class="sr-only">{c.label}</span>{:else if c.href}<a href={c.href} class="inline-flex items-center gap-1 hover:text-foreground">{c.label}<span aria-hidden="true" class="text-xs opacity-70">{c.sorted === 'asc' ? '▲' : c.sorted === 'desc' ? '▼' : '↕'}</span></a>{:else}{c.label}{/if}</th>{/each}</tr>
		</thead>
		<tbody>{@render children()}</tbody>
		{#if footer}<tfoot>{@render footer()}</tfoot>{/if}
	</table>
</div>
