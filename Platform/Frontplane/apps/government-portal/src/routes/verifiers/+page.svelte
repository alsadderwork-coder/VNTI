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
	import { page } from '$app/state';
	import { i18n } from '#lib/i18n.js';
	import type { PageProps } from './$types';

	let { data, form }: PageProps = $props();
	const { t, f: fmt } = $derived(i18n(page.data.locale));
	const when = (value: string | null | undefined) => fmt.dateTime(value);
</script>

<div class="grid gap-6">
	<div>
		<h1 class="text-2xl font-semibold">{t('nav.verifiers')}</h1>
		<p class="text-sm text-muted-foreground">{t('ver.description')}</p>
	</div>
	{#if form?.error}<Alert variant="destructive">{form.error}</Alert>{/if}
	{#if form?.done}<Alert>{form.done}</Alert>{/if}
	<Card>
		<CardContent class="pt-5">
			<table class="w-full text-sm">
				<thead class="text-start text-muted-foreground"><tr><th class="py-1">{t('ver.clientId')}</th><th>{t('case.name')}</th><th>{t('ver.claimSet')}</th><th>{t('staff.active')}</th><th>{t('ver.registered')}</th></tr></thead>
				<tbody>
					{#each data.verifiers as v (v.id)}
						<tr class="border-t">
							<td class="py-2 font-mono">{v.clientId}</td>
							<td>{v.name}</td>
							<td><Badge variant="outline">{v.claimSet}</Badge></td>
							<td>{v.active ? t('common.yes') : t('common.no')}</td>
							<td>{when(v.createdAt)}</td>
						</tr>
					{/each}
				</tbody>
			</table>
		</CardContent>
	</Card>
	<Card>
		<CardHeader><CardTitle>{t('ver.register')}</CardTitle><CardDescription>{t('ver.register.description')}</CardDescription></CardHeader>
		<CardContent>
			<form method="POST" action="?/register" class="grid gap-3">
				<div class="grid gap-3 sm:grid-cols-3">
					<Label>{t('ver.clientId')}<Input name="clientId" required /></Label>
					<Label>{t('case.name')}<Input name="name" required /></Label>
					<Label>{t('ver.claimSet')}<Select name="claimSet"><option value="carrier">{t('ver.carrier')}</option><option value="border">{t('ver.border')}</option></Select></Label>
				</div>
				<Label>{t('ver.jwk')}<Textarea name="publicJwk" required class="font-mono text-xs" /></Label>
				<div><Button type="submit">{t('ver.submit')}</Button></div>
			</form>
		</CardContent>
	</Card>
	<Card>
		<CardHeader><CardTitle>{t('carrier.title')}</CardTitle><CardDescription>{t('carrier.description')}</CardDescription></CardHeader>
		<CardContent class="grid gap-3">
			{#if data.carrierPolicy.current}
				{@const cp = data.carrierPolicy.current}
				<p class="text-sm">{t('carrier.current', { version: cp.version, target: cp.availabilityTargetPercent, fallback: t(`carrier.fallback.${cp.fallback}`), by: cp.createdBy, when: fmt.dateTime(cp.createdAt) })}</p>
			{/if}
			<form method="POST" action="?/carrierPolicy" class="grid gap-3">
				<div class="grid gap-3 sm:grid-cols-2">
					<Label>{t('carrier.target')}<Input name="availabilityTargetPercent" type="number" step="0.01" min={data.carrierPolicy.minimumAvailabilityPercent} max="100" required value={String(data.carrierPolicy.current?.availabilityTargetPercent ?? data.carrierPolicy.minimumAvailabilityPercent)} /></Label>
					<Label>{t('carrier.fallback')}<Select name="fallback" value={data.carrierPolicy.current?.fallback}>{#each data.carrierPolicy.fallbacks as fb (fb)}<option value={fb}>{t(`carrier.fallback.${fb}`)}</option>{/each}</Select></Label>
				</div>
				<Label>{t('carrier.instructions')}<Textarea name="instructions" required maxlength={2000} value={data.carrierPolicy.current?.instructions ?? ''} dir="auto" /></Label>
				<Label>{t('carrier.contact')}<Input name="contact" maxlength={300} value={data.carrierPolicy.current?.contact ?? ''} dir="auto" /></Label>
				<div><Button type="submit">{t('carrier.save')}</Button></div>
			</form>
		</CardContent>
	</Card>
</div>
