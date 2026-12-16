<script lang="ts">
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Textarea from '@vnti/ui/textarea.svelte';
	import Select from '@vnti/ui/select.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	let kind = $state('Correction');
	const { t, f, status } = $derived(i18n(data.locale));
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">{t('data.title')}</h1>
		<p class="text-sm text-muted-foreground">{t('data.lead')}</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}

	<Card>
		<CardHeader><CardTitle>{t('data.download.title')}</CardTitle><CardDescription>{t('data.download.lead')}</CardDescription></CardHeader>
		<CardContent><Button href="/data/export" variant="outline">{t('data.download.button')}</Button></CardContent>
	</Card>

	<Card>
		<CardHeader><CardTitle>{t('data.log.title')}</CardTitle><CardDescription>{t('data.log.lead')}</CardDescription></CardHeader>
		<CardContent>
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground">
					<tr><th class="py-1">{t('data.log.when')}</th><th>{t('data.log.recipient')}</th><th>{t('data.log.purpose')}</th><th>{t('data.log.fields')}</th></tr>
				</thead>
				<tbody>
					{#each data.disclosures as d, i (i)}
						<tr class="border-t align-top">
							<td class="py-2 whitespace-nowrap">{f.dateTime(d.at)}</td>
							<td><Badge variant="outline">{t(`data.log.kind.${d.recipientKind}`)}</Badge> <span dir="auto">{d.recipient}</span>{#if d.recipientKind === 'Verifier' || d.recipientKind === 'Carrier'} <span class="text-xs text-muted-foreground">({t('data.log.via', { destination: d.destination })})</span>{/if}</td>
							<td class="text-xs">
								<span dir="auto">{d.purpose}</span>
								{#if d.recipientKind === 'Destination'}
									<div class="text-muted-foreground">{t('data.log.consent')}{#if d.note} · <span dir="auto">{d.note}</span>{/if}</div>
								{:else if d.recipientKind === 'Country'}
									<div class="text-muted-foreground"><span dir="auto">{d.legalBasis}</span> · {t('data.log.releasedBy', { destination: d.destination })}</div>
								{/if}
							</td>
							<td class="font-mono text-xs" dir="ltr">{d.fields.join(', ')}</td>
						</tr>
					{:else}
						<tr><td colspan="4" class="py-4 text-center text-muted-foreground">{t('data.log.none')}</td></tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>

	<Card>
		<CardHeader><CardTitle>{t('data.request.title')}</CardTitle><CardDescription>{t('data.request.lead')}</CardDescription></CardHeader>
		<CardContent>
			<form method="POST" action="?/request" class="grid gap-4">
				<Label>{t('data.request.kind')}<Select name="kind" bind:value={kind}>
					<option value="Correction">{t('data.request.Correction')}</option>
					<option value="Restriction">{t('data.request.Restriction')}</option>
					<option value="Deletion">{t('data.request.Deletion')}</option>
				</Select></Label>
				{#if kind === 'Correction'}
					<div class="grid gap-4 sm:grid-cols-2">
						<Label>{t('field.givenNames')}<Input name="givenNames" required value={data.personal?.givenNames ?? ''} /></Label>
						<Label>{t('field.surname')}<Input name="surname" required value={data.personal?.surname ?? ''} /></Label>
						<Label>{t('field.dateOfBirth')}<Input name="dateOfBirth" type="date" required value={data.personal?.dateOfBirth ?? ''} /></Label>
						<Label>{t('field.nationalityShort')}<Input name="nationality" required minlength={3} maxlength={3} value={data.personal?.nationality ?? ''} /></Label>
					</div>
				{:else if kind === 'Deletion'}
					<Alert>{t('data.request.deletionNote')}</Alert>
				{/if}
				<Label>{t('field.reason')}<Textarea name="reason" required maxlength={2000} /></Label>
				<div><Button type="submit">{t('data.request.send')}</Button></div>
			</form>
		</CardContent>
	</Card>

	{#if data.requests.length}
		<Card>
			<CardHeader><CardTitle>{t('data.requests.title')}</CardTitle></CardHeader>
			<CardContent class="grid gap-3 text-sm">
				{#each data.requests as r (r.id)}
					<div class="rounded-md border p-3">
						<div class="flex justify-between"><span class="font-medium">{t(`data.request.${r.kind}`)}</span><Badge variant={r.status === 'Approved' ? 'success' : r.status === 'Rejected' ? 'destructive' : 'secondary'}>{status(r.status)}</Badge></div>
						<div class="text-xs text-muted-foreground">{t('data.requests.sent', { when: f.dateTime(r.createdAt) })}</div>
						<div>{r.reason}</div>
						{#if r.proposed}<div class="text-xs">{t('data.requests.proposed')} {r.proposed.givenNames} {r.proposed.surname}, {r.proposed.dateOfBirth}, {r.proposed.nationality}</div>{/if}
						{#if r.decisionNote}<div class="mt-1">{t('data.requests.decision')} {r.decisionNote}</div>{/if}
						{#if r.erasureDueAt}<div class="text-xs text-muted-foreground">{t('data.requests.erasure', { when: f.date(r.erasureDueAt) })}</div>{/if}
					</div>
				{/each}
			</CardContent>
		</Card>
	{/if}
</div>
