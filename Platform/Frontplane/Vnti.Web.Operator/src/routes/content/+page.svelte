<script lang="ts">
	import PageHeader from '@vnti/ui/page-header.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Card from '@vnti/ui/card.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Table from '@vnti/ui/table.svelte';
	import { Newspaper, Plus, Trash2 } from '@lucide/svelte';
	import { page } from '$app/state';
	import { replaceState } from '$app/navigation';
	import { toast } from 'svelte-sonner';
	import { untrack } from 'svelte';
	import { i18n } from '#lib/i18n.js';
	import type { LocalText, SharedContent } from '#lib/types.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f, status } = $derived(i18n(data.locale));

	// ADR-073: the editor works on the draft, else on a copy of the published version. English and Arabic are edited
	// here; other languages already in the content are kept as they are.
	const start = untrack(() => data.state.draft?.content ?? data.state.published?.content ?? {});
	const text = (v: LocalText | null | undefined): LocalText => ({ en: '', ar: '', ...(v ?? {}) });
	let hero = $state({ title: text(start.hero?.title), subtitle: text(start.hero?.subtitle) });
	let steps = $state((start.steps ?? []).map((s) => ({ title: text(s.title), text: text(s.text) })));
	let questions = $state((start.questions ?? []).map((q) => ({ question: text(q.question), answer: text(q.answer) })));
	let notices = $state((start.notices ?? []).map((n) => ({ title: text(n.title), text: text(n.text), level: n.level === 'warning' ? 'warning' : 'info' })));
	let potential = $state(start.potentialCountries ? JSON.stringify(start.potentialCountries, null, 2) : '');
	let terms = $state(text(start.terms?.text));
	let jsonError = $state(false);

	const clean = (v: LocalText) => {
		const out = Object.fromEntries(Object.entries(v).filter(([, s]) => s.trim() !== '').map(([k, s]) => [k, s.trim()]));
		return Object.keys(out).length ? out : null;
	};
	const body = $derived.by((): string => {
		let data: unknown = null;
		try {
			data = potential.trim() ? JSON.parse(potential) : null;
		} catch {
			data = undefined;
		}
		const content: SharedContent = {
			hero: clean(hero.title) || clean(hero.subtitle) ? { title: clean(hero.title), subtitle: clean(hero.subtitle) } : null,
			steps: steps.map((s) => ({ title: clean(s.title), text: clean(s.text) })),
			questions: questions.map((q) => ({ question: clean(q.question), answer: clean(q.answer) })),
			notices: notices.map((n) => ({ title: clean(n.title), text: clean(n.text), level: n.level })),
			potentialCountries: data ?? null,
			terms: clean(terms) ? { text: clean(terms) } : null
		};
		return JSON.stringify(content);
	});

	function checkJson(event: SubmitEvent) {
		if (!potential.trim()) return;
		try {
			JSON.parse(potential);
			jsonError = false;
		} catch {
			jsonError = true;
			event.preventDefault();
		}
	}

	$effect(() => {
		const key = page.url.searchParams.get('done');
		if (!key) return;
		toast.success(t(key));
		untrack(() => {
			const url = new URL(page.url.href);
			url.searchParams.delete('done');
			replaceState(url, page.state);
		});
	});

	const draft = $derived(data.state.draft);
	const published = $derived(data.state.published);
</script>

{#snippet languages(value: LocalText, multiline: boolean, required: boolean)}
	<div class="grid gap-2 sm:grid-cols-2">
		<Label>{t('cn.english')}
			{#if multiline}<Textarea bind:value={value.en} rows={3} {required} />{:else}<Input bind:value={value.en} {required} />{/if}
		</Label>
		<Label>{t('cn.arabic')}
			{#if multiline}<Textarea bind:value={value.ar} rows={3} dir="rtl" />{:else}<Input bind:value={value.ar} dir="rtl" />{/if}
		</Label>
	</div>
{/snippet}

<PageHeader title={t('cn.title')} subtitle={t('cn.lead')} icon={Newspaper}>
	{#snippet badges()}
		{#if published}<Badge variant="success">{t('cn.published', { version: published.versionNumber })}</Badge>{/if}
		{#if draft}<Badge variant="warning">{t('cn.draft', { version: draft.versionNumber })}</Badge>{/if}
	{/snippet}
</PageHeader>

{#if form?.error}<Alert variant="destructive" formError class="mt-4">{form.error === 'content' ? t('cn.badJson') : form.error}</Alert>{/if}
{#if !published}<Alert class="mt-4">{t('cn.noPublished')}</Alert>{/if}
{#if !draft}<p class="mt-4 text-sm text-muted-foreground">{t('cn.noDraft')}</p>{/if}
{#if draft?.problems.length}
	<Alert variant="destructive" class="mt-4">
		<p class="font-medium">{t('cn.problems')}</p>
		<ul class="mt-1 list-disc ps-5">{#each draft.problems as p (p)}<li>{p}</li>{/each}</ul>
	</Alert>
{/if}

<form method="POST" action="?/save" class="mt-4 grid gap-4" onsubmit={checkJson}>
	<input type="hidden" name="content" value={body} />

	<Card class="grid gap-4 p-4">
		<h2 class="text-lg font-semibold">{t('cn.hero')}</h2>
		<p class="text-sm font-medium">{t('cn.heroTitle')}</p>
		{@render languages(hero.title, false, false)}
		<p class="text-sm font-medium">{t('cn.heroSubtitle')}</p>
		{@render languages(hero.subtitle, true, false)}
	</Card>

	<Card class="grid gap-4 p-4">
		<div class="flex items-center justify-between gap-3">
			<h2 class="text-lg font-semibold">{t('cn.steps')}</h2>
			<Button type="button" size="sm" variant="outline" disabled={steps.length >= 8} onclick={() => steps.push({ title: text(null), text: text(null) })}><Plus />{t('cn.add')}</Button>
		</div>
		{#each steps as step, i (i)}
			<div class="grid gap-3 rounded-lg border p-4">
				<div class="flex items-center justify-between"><p class="font-medium">{t('cn.step', { n: i + 1 })}</p><Button type="button" size="sm" variant="ghost" onclick={() => steps.splice(i, 1)}><Trash2 />{t('cn.remove')}</Button></div>
				<p class="text-sm">{t('cn.stepTitle')}</p>
				{@render languages(step.title, false, true)}
				<p class="text-sm">{t('cn.stepText')}</p>
				{@render languages(step.text, true, false)}
			</div>
		{/each}
	</Card>

	<Card class="grid gap-4 p-4">
		<div class="flex items-center justify-between gap-3">
			<h2 class="text-lg font-semibold">{t('cn.questions')}</h2>
			<Button type="button" size="sm" variant="outline" disabled={questions.length >= 30} onclick={() => questions.push({ question: text(null), answer: text(null) })}><Plus />{t('cn.add')}</Button>
		</div>
		{#each questions as q, i (i)}
			<div class="grid gap-3 rounded-lg border p-4">
				<div class="flex items-center justify-end"><Button type="button" size="sm" variant="ghost" onclick={() => questions.splice(i, 1)}><Trash2 />{t('cn.remove')}</Button></div>
				<p class="text-sm">{t('cn.question')}</p>
				{@render languages(q.question, false, true)}
				<p class="text-sm">{t('cn.answer')}</p>
				{@render languages(q.answer, true, true)}
			</div>
		{/each}
	</Card>

	<Card class="grid gap-4 p-4">
		<div class="flex items-center justify-between gap-3">
			<h2 class="text-lg font-semibold">{t('cn.notices')}</h2>
			<Button type="button" size="sm" variant="outline" disabled={notices.length >= 5} onclick={() => notices.push({ title: text(null), text: text(null), level: 'info' })}><Plus />{t('cn.add')}</Button>
		</div>
		{#each notices as n, i (i)}
			<div class="grid gap-3 rounded-lg border p-4">
				<div class="flex items-center justify-between gap-3">
					<p class="font-medium">{t('cn.notice', { n: i + 1 })}</p>
					<div class="flex items-center gap-2">
						<label class="flex items-center gap-2 text-sm">{t('cn.level')}
							<select bind:value={n.level} class="h-9 rounded-md border bg-background px-2 text-sm">
								<option value="info">{t('cn.level.info')}</option>
								<option value="warning">{t('cn.level.warning')}</option>
							</select>
						</label>
						<Button type="button" size="sm" variant="ghost" onclick={() => notices.splice(i, 1)}><Trash2 />{t('cn.remove')}</Button>
					</div>
				</div>
				<p class="text-sm">{t('cn.noticeTitle')}</p>
				{@render languages(n.title, false, true)}
				<p class="text-sm">{t('cn.noticeText')}</p>
				{@render languages(n.text, true, false)}
			</div>
		{/each}
	</Card>

	<!-- ADR-098: the terms a traveller agrees to with an application. -->
	<Card class="grid gap-3 p-4">
		<div class="flex flex-wrap items-center justify-between gap-3">
			<h2 class="text-lg font-semibold">{t('cn.terms')}</h2>
			<Badge variant={published?.content.terms ? 'success' : 'warning'}>{published?.content.terms ? t('cn.termsVersion', { version: published.content.terms.version ?? 0 }) : t('cn.termsDemo')}</Badge>
		</div>
		<p class="text-sm text-muted-foreground">{t('cn.termsLead')}</p>
		<div class="grid gap-3 lg:grid-cols-2">
			<Label>{t('cn.english')}<Textarea bind:value={terms.en} rows={16} maxlength={40000} required={!!terms.ar.trim()} /></Label>
			<Label>{t('cn.arabic')}<Textarea bind:value={terms.ar} rows={16} maxlength={40000} dir="rtl" /></Label>
		</div>
	</Card>

	<Card class="grid gap-3 p-4">
		<h2 class="text-lg font-semibold">{t('cn.potential')}</h2>
		<p class="text-sm text-muted-foreground">{t('cn.potentialLead')}</p>
		<Textarea bind:value={potential} rows={8} class="font-mono text-xs" spellcheck="false" />
		{#if jsonError}<p class="text-sm text-destructive">{t('cn.badJson')}</p>{/if}
	</Card>

	<div class="flex flex-wrap gap-2"><Button type="submit">{t('cn.saveDraft')}</Button></div>
</form>

{#if draft}
	<Card class="mt-4 grid gap-3 p-4">
		<p class="text-sm text-muted-foreground">{t('cn.signed')}</p>
		<form method="POST" action="?/publish" class="flex flex-wrap items-end gap-3">
			<Label class="min-w-64 flex-1">{t('cn.changeNote')}<Input name="changeNote" maxlength={500} /></Label>
			<Button type="submit" disabled={draft.problems.length > 0}>{t('cn.publish')}</Button>
		</form>
		<form method="POST" action="?/discard"><Button type="submit" variant="outline" size="sm">{t('cn.discard')}</Button></form>
	</Card>
{/if}

{#if data.state.history.length}
	<section class="mt-5">
		<h2 class="text-lg font-semibold">{t('cn.history')}</h2>
		<Table class="mt-3" columns={['#', t('common.status'), t('cn.changeNote'), t('common.date')]}>
			{#each data.state.history as v (v.id)}
				<tr>
					<td>{v.versionNumber}</td>
					<td><Badge variant={v.status === 'published' ? 'success' : v.status === 'draft' ? 'warning' : 'secondary'}>{status(v.status)}</Badge></td>
					<td>{v.changeNote ?? '·'}</td>
					<td>{f.dateTime(v.publishedAt ?? v.updatedAt ?? v.createdAt)}{#if v.publishedBy} · {v.publishedBy}{/if}</td>
				</tr>
			{/each}
		</Table>
	</section>
{/if}
