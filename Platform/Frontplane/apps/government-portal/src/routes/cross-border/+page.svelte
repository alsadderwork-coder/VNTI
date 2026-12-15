<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status, scope } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
	const scopes = (values: string[]) => values.map(scope).join(t('common.listSeparator'));
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">{t('xb.title')}</h1>
		<p class="text-sm text-muted-foreground">{t('xb.description')}</p>
	</div>

	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<a class="text-sm underline" href={data.all ? '/cross-border' : '/cross-border?all=1'}>{data.all ? t('xb.pendingOnly') : t('xb.showDecided')}</a>

	{#each data.requests as r (r.id)}
		<Card>
			<CardHeader>
				<div class="flex flex-wrap items-center justify-between gap-2">
					<CardTitle>{t('xb.from', { country: r.counterpartCountry, number: r.applicationNumber })}</CardTitle>
					<Badge variant={(r.status === 'Pending' ? 'warning' : 'outline') as never}>{status(r.status)}</Badge>
				</div>
				<CardDescription>{t('xb.received', { when: when(r.requestedAt) })}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-3 text-sm">
				<div class="grid grid-cols-[8rem_1fr] gap-1">
					<div class="text-muted-foreground">{t('case.ask.purpose')}</div><div dir="auto">{r.purpose}</div>
					<div class="text-muted-foreground">{t('case.ask.legalBasis')}</div><div dir="auto">{r.legalBasis}</div>
					<div class="text-muted-foreground">{t('xb.askedFor')}</div><div>{scopes(r.scope)}</div>
					<div class="text-muted-foreground">{t('xb.requestedBy')}</div><div class="font-mono text-xs">{r.requestedBy}</div>
				</div>
				{#if r.status === 'Pending'}
					<form method="POST" action="?/decide" class="grid gap-3 border-t pt-3">
						<input type="hidden" name="id" value={r.id} />
						<fieldset class="grid gap-1">
							<legend class="mb-1 font-medium">{t('xb.scopes')}</legend>
							{#each r.scope as sc (sc)}
								<label class="flex items-center gap-2"><input type="checkbox" name="scope" value={sc} /> {scope(sc)} ({r.availableRecords?.[sc] ?? 0})</label>
							{/each}
						</fieldset>
						<div class="flex flex-wrap gap-2">
							<Select name="decision" class="w-48">
								<option value="release">{t('xb.release')}</option>
								<option value="refuse">{t('xb.refuse')}</option>
							</Select>
							<Input name="note" required maxlength={500} placeholder={t('xb.note')} class="flex-1" />
							<Button type="submit">{t('xb.record')}</Button>
						</div>
					</form>
				{:else}
					<div class="text-muted-foreground">
						{status(r.status)} {when(r.decidedAt)}{r.releasedScope.length ? `: ${scopes(r.releasedScope)}` : ''}. {r.decisionNote ?? ''}
					</div>
				{/if}
			</CardContent>
		</Card>
	{:else}
		<Card><CardContent class="py-6 text-sm text-muted-foreground">{t('xb.none')}</CardContent></Card>
	{/each}
</div>
