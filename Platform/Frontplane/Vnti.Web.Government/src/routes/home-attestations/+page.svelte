<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt, status } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">{t('ha.title')}</h1>
		<p class="text-sm text-muted-foreground">{t('ha.description')}</p>
	</div>

	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<a class="text-sm underline" href={data.all ? '/home-attestations' : '/home-attestations?all=1'}>{data.all ? t('ha.pendingOnly') : t('ha.showDecided')}</a>

	{#each data.cases as c (c.id)}
		<Card>
			<CardHeader>
				<div class="flex flex-wrap items-center justify-between gap-2">
					<CardTitle dir="auto">{c.applicantName}</CardTitle>
					<Badge variant={(c.status === 'Pending' ? 'warning' : c.status === 'Issued' ? 'success' : 'outline') as never}>{status(c.status)}</Badge>
				</div>
				<CardDescription>{t('ha.received', { when: when(c.receivedAt) })}</CardDescription>
			</CardHeader>
			<CardContent class="grid gap-3 text-sm">
				<div class="grid grid-cols-[10rem_1fr] gap-1">
					<div class="text-muted-foreground">{t('case.dateOfBirth')}</div><div>{c.dateOfBirth}</div>
					<div class="text-muted-foreground">{t('apps.nationality')}</div><div>{c.nationality}</div>
					<div class="text-muted-foreground">{t('case.document')}</div><div class="font-mono" dir="ltr">{c.documentIssuingCountry} {c.documentNumber}</div>
					<div class="text-muted-foreground">{t('case.expires')}</div><div>{c.documentExpiresOn}</div>
					<div class="text-muted-foreground">{t('case.chip')}</div><div>{status(c.chipStatus)}</div>
					<div class="text-muted-foreground">{t('ha.evidence')}</div>
					<div>{#each c.evidence as e, i (i)}<div>{e.kind}: {status(e.outcome)}{e.confidence != null ? ` (${e.confidence})` : ''} · {e.provider}</div>{:else}-{/each}</div>
					{#if c.decidedAt}
						<div class="text-muted-foreground">{t('ha.decided')}</div><div>{when(c.decidedAt)} · <span class="font-mono text-xs">{c.decidedBy}</span>{c.reason ? ` · ${c.reason}` : ''}</div>
					{/if}
					{#if c.expiresAt}<div class="text-muted-foreground">{t('ha.expires')}</div><div>{when(c.expiresAt)}</div>{/if}
				</div>
				{#if c.status === 'Pending'}
					<div class="grid gap-3 border-t pt-3 sm:grid-cols-2">
						<form method="POST" action="?/issue" class="grid gap-2">
							<input type="hidden" name="id" value={c.id} />
							<Input name="validityDays" type="number" min="1" max="1826" placeholder={t('ha.validityDays')} />
							<Input name="note" maxlength={500} placeholder={t('ha.note')} />
							<div><Button type="submit" size="sm">{t('ha.issue')}</Button></div>
						</form>
						<form method="POST" action="?/refuse" class="grid gap-2">
							<input type="hidden" name="id" value={c.id} />
							<Input name="reason" required maxlength={1000} placeholder={t('ha.reason')} />
							<div><Button type="submit" size="sm" variant="outline">{t('ha.refuse')}</Button></div>
						</form>
					</div>
				{:else if c.status === 'Issued'}
					<form method="POST" action="?/revoke" class="flex flex-wrap items-end gap-2 border-t pt-3">
						<input type="hidden" name="id" value={c.id} />
						<Input name="reason" required maxlength={1000} placeholder={t('ha.reason')} class="w-72" />
						<Button type="submit" size="sm" variant="destructive">{t('ha.revoke')}</Button>
					</form>
				{/if}
			</CardContent>
		</Card>
	{:else}
		<Alert>{t('ha.none')}</Alert>
	{/each}
</div>
