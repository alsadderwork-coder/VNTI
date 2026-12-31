<script lang="ts">
	import { MessageSquareText } from '@lucide/svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { CaseDetail } from '#lib/types.js';
	import { page } from '$app/state';
	import CaseCard from './CaseCard.svelte';
	import Field from './Field.svelte';

	let { d, answers, class: className }: { d: CaseDetail; answers: NonNullable<CaseDetail['answers']>; class?: string } = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
</script>

<CaseCard id="answers" icon={MessageSquareText} title={t('case.answers')} description={t('case.answers.help')} class={className}>
	{#if answers.length}
		<dl class="grid grid-cols-[repeat(auto-fill,minmax(min(100%,16rem),1fr))] gap-x-4 gap-y-3">
			{#each answers as a (a.id)}<Field label={a.label} note={a.form ? t('case.answers.form', { form: a.form }) : undefined}><bdi>{a.value}</bdi></Field>{/each}
		</dl>
	{/if}
	{#if d.informationRequests.length}
		<h3 class={['text-xs font-semibold text-muted-foreground', answers.length && 'border-t pt-3']}>{t('case.answers.questions')}</h3>
		{#each d.informationRequests as r (r.id)}
			<div class="ms-auto grid max-w-[88%] gap-1 rounded-xl rounded-ee-sm bg-primary/10 px-3 py-2 text-sm">
				<div class="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">{t('case.rfi.asked', { asked: fmt.dateTime(r.requestedAt), due: fmt.dateTime(r.respondBy) })} <Badge variant="outline">{status(r.status)}</Badge></div>
				<div dir="auto">{r.question}</div>
				{#if r.documents?.length}<div class="text-xs">{t('case.rfi.documents')} {r.documents.map((x) => x.name).join(t('common.listSeparator'))}</div>{/if}
				{#if r.formName}<div class="text-xs">{t('case.rfi.form')} {r.formName}</div>{/if}
			</div>
			{#if r.respondedAt || r.response || r.answers?.length}
				<div class="me-auto grid max-w-[88%] gap-1 rounded-xl rounded-es-sm bg-muted px-3 py-2 text-sm">
					<div class="text-xs text-muted-foreground">{t('case.answers.traveller', { when: fmt.dateTime(r.respondedAt) })}</div>
					{#if r.response}<div dir="auto">{r.response}</div>{/if}
					{#if r.answers?.length}
						<dl class="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-xs">{#each r.answers as a (a.field)}<dt class="text-muted-foreground" dir="auto">{a.label}</dt><dd dir="auto">{a.value}</dd>{/each}</dl>
					{/if}
					{#if r.documents?.length}<div class="text-xs text-muted-foreground">{t('case.answers.files')}</div>{/if}
				</div>
			{/if}
		{/each}
	{/if}
</CaseCard>
