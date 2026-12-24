<script lang="ts">
	import { goto } from '$app/navigation';
	import EditorHeader from '#lib/EditorHeader.svelte';
	import { inputClass } from '@vnti/ui/input.svelte';
	import { textareaClass } from '@vnti/ui/textarea.svelte';
	import { cn } from '@vnti/ui/utils';
	import { untrack } from 'svelte';
	import { enhance } from '@vnti/ui/enhance';
	import { page } from '$app/state';
	import { toast } from 'svelte-sonner';
	import { Save, Send, CheckCheck, Undo2, Boxes, Trash2 } from '@lucide/svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Dialog from '@vnti/ui/dialog.svelte';
	import FlowDesigner from '#lib/designer/FlowDesigner.svelte';
	import type { Step } from '#lib/workflow.js';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, status } = $derived(i18n(page.data.locale));
	const locale = $derived(page.data.locale as 'en' | 'ar');
	const block = $derived(data.block);
	const editable = $derived(block.status === 'Draft');
	let steps = $state<Step[]>(untrack(() => structuredClone(data.block.steps)));
	let name = $state(untrack(() => data.block.name));
	let description = $state(untrack(() => data.block.description ?? ''));
	let submitOpen = $state(false);
	let returnOpen = $state(false);

	async function save() {
		const response = await fetch(`/workflows/blocks/${block.id}/ops`, {
			method: 'POST',
			headers: { 'content-type': 'application/json' },
			body: JSON.stringify({ code: block.code, name, description: description || null, steps: $state.snapshot(steps) })
		});
		const result = await response.json();
		// ADR-059: back to the table page once the change is saved.
		if (response.ok) await goto('/workflows/blocks?done=des.saved');
		else toast.error(result.error);
	}
	$effect(() => {
		if (form?.error) toast.error(form.error);
	});
</script>

<div class="grid gap-3">
	<EditorHeader backHref="/workflows/blocks" backLabel={t('common.back')} icon={Boxes} bind:name nameLabel={t('case.name')} {editable}>
		{#snippet detail()}<code>{block.code}</code> v{block.versionNumber}{/snippet}
		{#snippet badges()}<Badge variant={block.status === 'Published' ? 'success' : 'warning'}>{status(block.status)}</Badge>{/snippet}
		{#snippet actions()}
			{#if editable}
				<Button size="sm" variant="outline" onclick={save}><Save class="size-4" />{t('prod.save')}</Button>
				<Button size="sm" onclick={() => (submitOpen = true)}><Send class="size-4" />{t('prod.submit')}</Button>
				<form method="POST" action="?/remove" onsubmit={(e) => { if (!confirm(t('common.deleteDraftConfirm'))) e.preventDefault(); }}><Button size="sm" variant="ghost" type="submit" class="text-destructive"><Trash2 class="size-4" />{t('common.deleteDraft')}</Button></form>
			{:else if block.status === 'AwaitingApproval' && block.submittedBy !== data.me}
				<form method="POST" action="?/approve" use:enhance><Button size="sm" type="submit"><CheckCheck class="size-4" />{t('prod.approve')}</Button></form>
				<Button size="sm" variant="outline" onclick={() => (returnOpen = true)}><Undo2 class="size-4" />{t('prod.return')}</Button>
			{:else if block.status === 'AwaitingApproval'}
				<span class="self-center text-xs text-muted-foreground">{t('prod.waiting')}</span>
			{/if}
		{/snippet}
	</EditorHeader>
	{#if editable}
		<input class={inputClass} aria-label={t('des.description')} placeholder={t('des.description')} bind:value={description} />
	{/if}
	<Alert>{t('blk.rules')}</Alert>
	{#if block.changeNote}<Alert title={t('des.changeNote')}>{block.changeNote}</Alert>{/if}
	<div class="lg:h-[calc(100dvh-19rem)] lg:min-h-[34rem]">
		<FlowDesigner bind:steps catalogue={data.catalogue} connections={data.connections} readonly={!editable} mode="block" {locale} {t} />
	</div>
</div>

<Dialog bind:open={submitOpen} title={t('des.submitTitle')} description={t('blk.submitHelp')}>
	<form method="POST" action="?/submit" class="grid gap-3" use:enhance={() => async ({ update }) => { submitOpen = false; await update(); }}>
		<textarea name="changeNote" required minlength="3" class={cn(textareaClass, 'min-h-24')} aria-label={t('des.changeNote')} placeholder={t('des.changeNotePlaceholder')}></textarea>
		<Button type="submit"><Send class="size-4" />{t('prod.submit')}</Button>
	</form>
</Dialog>
<Dialog bind:open={returnOpen} title={t('prod.return')}>
	<form method="POST" action="?/return" class="grid gap-3" use:enhance={() => async ({ update }) => { returnOpen = false; await update(); }}>
		<textarea name="reason" required class={cn(textareaClass, 'min-h-24')} aria-label={t('common.reason')} placeholder={t('common.reason')}></textarea>
		<Button type="submit" variant="outline">{t('prod.return')}</Button>
	</form>
</Dialog>
