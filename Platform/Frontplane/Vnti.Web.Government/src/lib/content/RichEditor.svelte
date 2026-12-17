<script lang="ts">
	import { inputClass } from '@vnti/ui/input.svelte';
	import { onDestroy, onMount } from 'svelte';
	import { Editor } from '@tiptap/core';
	import { StarterKit } from '@tiptap/starter-kit';
	import { Bold, Italic, Underline, Strikethrough, Heading2, Heading3, List, ListOrdered, Quote, Minus, Link2, Link2Off, Undo2, Redo2 } from '@lucide/svelte';
	import { dirOf, isBlankDoc, safeHref, type RichDoc } from '@vnti/ui/content-languages';
	import { cn } from '@vnti/ui/utils';

	/**
	 * Rich-text editing for service content (ADR-040 amendment), on Tiptap. Only the elements the node accepts are
	 * enabled: headings 2 to 4, lists, quote, rule, bold, italic, underline, strike-through and https or mailto links.
	 * The value is the document tree, never HTML.
	 */
	let {
		value = $bindable(),
		language,
		label,
		editable = true,
		onchange,
		t
	}: { value: RichDoc | null | undefined; language: string; label: string; editable?: boolean; onchange?: () => void; t: (key: string) => string } = $props();

	let element: HTMLDivElement;
	let holder = $state<{ editor: Editor | null }>({ editor: null });
	let linkOpen = $state(false);
	let href = $state('');

	onMount(() => {
		holder.editor = new Editor({
			element,
			editable,
			extensions: [
				StarterKit.configure({
					heading: { levels: [2, 3, 4] },
					code: false,
					codeBlock: false,
					link: { openOnClick: false, autolink: true, protocols: ['mailto'], defaultProtocol: 'https', isAllowedUri: (url) => safeHref(url) !== null }
				})
			],
			content: value && value.type === 'doc' ? (value as unknown as Record<string, unknown>) : '',
			editorProps: { attributes: { class: 'rich-text min-h-28 px-3 py-2 outline-none', 'aria-label': label, dir: dirOf(language), lang: language } },
			onUpdate: ({ editor }) => {
				const doc = editor.getJSON() as RichDoc;
				value = isBlankDoc(doc) ? undefined : doc;
				onchange?.();
			},
			onTransaction: ({ editor }) => {
				holder = { editor };
			}
		});
	});
	onDestroy(() => holder.editor?.destroy());

	const editor = $derived(holder.editor);
	const tools = $derived(
		editor
			? [
					{ icon: Bold, label: t('rte.bold'), active: editor.isActive('bold'), run: () => editor.chain().focus().toggleBold().run() },
					{ icon: Italic, label: t('rte.italic'), active: editor.isActive('italic'), run: () => editor.chain().focus().toggleItalic().run() },
					{ icon: Underline, label: t('rte.underline'), active: editor.isActive('underline'), run: () => editor.chain().focus().toggleUnderline().run() },
					{ icon: Strikethrough, label: t('rte.strike'), active: editor.isActive('strike'), run: () => editor.chain().focus().toggleStrike().run() },
					{ icon: Heading2, label: t('rte.heading'), active: editor.isActive('heading', { level: 2 }), run: () => editor.chain().focus().toggleHeading({ level: 2 }).run() },
					{ icon: Heading3, label: t('rte.subheading'), active: editor.isActive('heading', { level: 3 }), run: () => editor.chain().focus().toggleHeading({ level: 3 }).run() },
					{ icon: List, label: t('rte.bullets'), active: editor.isActive('bulletList'), run: () => editor.chain().focus().toggleBulletList().run() },
					{ icon: ListOrdered, label: t('rte.numbers'), active: editor.isActive('orderedList'), run: () => editor.chain().focus().toggleOrderedList().run() },
					{ icon: Quote, label: t('rte.quote'), active: editor.isActive('blockquote'), run: () => editor.chain().focus().toggleBlockquote().run() },
					{ icon: Minus, label: t('rte.rule'), active: false, run: () => editor.chain().focus().setHorizontalRule().run() }
				]
			: []
	);

	function openLink() {
		href = (editor?.getAttributes('link').href as string | undefined) ?? 'https://';
		linkOpen = true;
	}
	function applyLink() {
		if (!editor) return;
		if (safeHref(href)) editor.chain().focus().extendMarkRange('link').setLink({ href }).run();
		linkOpen = false;
	}
</script>

<div class={cn('min-w-0 rounded-lg border bg-card focus-within:border-ring focus-within:ring-[3px] focus-within:ring-ring/50', !editable && 'opacity-80')}>
	{#if editable && editor}
		<div class="flex flex-wrap items-center gap-0.5 border-b p-1" role="toolbar" aria-label={label}>
			{#each tools as tool (tool.label)}
				<button type="button" class={cn('rounded p-1.5 text-muted-foreground hover:bg-muted hover:text-foreground', tool.active && 'bg-primary/10 text-primary')} title={tool.label} aria-label={tool.label} aria-pressed={tool.active} onclick={tool.run}><tool.icon class="size-4" /></button>
			{/each}
			<span class="mx-1 h-5 w-px bg-border"></span>
			<button type="button" class={cn('rounded p-1.5 text-muted-foreground hover:bg-muted', editor.isActive('link') && 'bg-primary/10 text-primary')} title={t('rte.link')} aria-label={t('rte.link')} onclick={openLink}><Link2 class="size-4" /></button>
			{#if editor.isActive('link')}
				<button type="button" class="rounded p-1.5 text-muted-foreground hover:bg-muted" title={t('rte.unlink')} aria-label={t('rte.unlink')} onclick={() => editor.chain().focus().unsetLink().run()}><Link2Off class="size-4" /></button>
			{/if}
			<span class="ms-auto flex">
				<button type="button" class="rounded p-1.5 text-muted-foreground hover:bg-muted disabled:opacity-40" title={t('rte.undo')} aria-label={t('rte.undo')} disabled={!editor.can().undo()} onclick={() => editor.chain().focus().undo().run()}><Undo2 class="size-4" /></button>
				<button type="button" class="rounded p-1.5 text-muted-foreground hover:bg-muted disabled:opacity-40" title={t('rte.redo')} aria-label={t('rte.redo')} disabled={!editor.can().redo()} onclick={() => editor.chain().focus().redo().run()}><Redo2 class="size-4" /></button>
			</span>
		</div>
		{#if linkOpen}
			<div class="flex items-center gap-2 border-b bg-muted/40 p-2">
				<input class={cn(inputClass, 'flex-1')} dir="ltr" bind:value={href} placeholder="https://" aria-label={t('rte.link')} onkeydown={(e) => e.key === 'Enter' && (e.preventDefault(), applyLink())} />
				<button type="button" class="h-8 rounded-md bg-primary px-3 text-xs font-medium text-primary-foreground disabled:opacity-50" disabled={!safeHref(href)} onclick={applyLink}>{t('rte.apply')}</button>
				<button type="button" class="h-8 rounded-md px-2 text-xs" onclick={() => (linkOpen = false)}>{t('rte.cancel')}</button>
			</div>
		{/if}
	{/if}
	<div bind:this={element}></div>
</div>
