<script lang="ts">
	import { untrack } from 'svelte';
	import { BookUser, UserRound } from '@lucide/svelte';
	import Table from '@vnti/ui/table.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Badge from '@vnti/ui/badge.svelte';
	import Alert from '@vnti/ui/alert.svelte';
	import Select from '@vnti/ui/select.svelte';
	import DatePicker from '@vnti/ui/date-picker.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import { worldCountryOptions } from '@vnti/ui/countries';
	import { statusVariant } from '#lib/index.js';
	import { i18n } from '#lib/i18n.js';
	import type { Locale } from '@vnti/ui/i18n';
	import type { DocumentTypeView, ProfileView } from '#lib/types.js';

	/** ADR-063: shared by the profile page and the guided application (walkthrough items 15 and 18). */
	type Data = { profile: ProfileView; locale: Locale; homeCountry: string; homeNationality: string; otherMemberNationalities: string[]; documentTypes: DocumentTypeView[] };
	// Ahmad 22 December 2026: embedded, the fields belong to the caller's form and its one Save button.
	let { data, form, action = '', embedded = false }: { data: Data; form?: { section?: string; error?: string; saved?: boolean } | null; action?: string; embedded?: boolean } = $props();
	const profile = $derived(data.profile);
	const { t, f, status } = $derived(i18n(data.locale));
	const scopeWorld = $derived(t('country.scope.world'));
	const world = $derived(worldCountryOptions(data.locale));
	const tomorrow = new Date(Date.now() + 86_400_000).toISOString().slice(0, 10);
	const activeDocument = $derived(profile.documents.find((d) => d.status === 'Active' && d.documentType === 'P'));
	const typeLabel = (code: string) => data.documentTypes.find((t) => t.code === code)?.label ?? code;
	const nationality = $derived(profile.registeredNationality ?? profile.personal?.nationality ?? '');
	// Embedded, the fields show the passport in use (Ahmad 23 December 2026: going back must not show them empty). The
	// server saves them only when one was changed. The profile page's own "add" form starts empty.
	const kept = $derived(embedded ? activeDocument : undefined);
</script>

<Card>
	<CardHeader icon={BookUser}>
		<CardTitle>{t('profile.documents.title')}</CardTitle>
		<CardDescription>{t('profile.documents.lead')}</CardDescription>
	</CardHeader>
	<CardContent class="grid gap-4">
		{#if profile.documents.length}
			<Table columns={['type', 'number', 'issuer', 'expires', 'chip', 'status'].map((k) => t(`profile.documents.${k}`))}>
					{#each profile.documents as doc (doc.id)}
						<tr>
							<td>{typeLabel(doc.documentType)}</td>
							<td class="font-mono"><span dir="ltr">{doc.numberMasked}</span></td>
							<td>{doc.issuingCountry}</td>
							<td>{f.date(doc.expiresOn)}</td>
							<td>{status(doc.chipStatus)}</td>
							<td><Badge variant={statusVariant(doc.status) as never}>{status(doc.status)}</Badge></td>
						</tr>
					{/each}
			</Table>
		{/if}
		{#if embedded && activeDocument}<p class="text-sm text-muted-foreground">{t('profile.documents.newOnly')}</p>{/if}
		<svelte:element this={embedded ? 'div' : 'form'} method={embedded ? undefined : 'POST'} action={embedded ? undefined : `${action}?/document`} class="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">
			{#if form?.section === 'document' && form.error}<Alert variant="destructive" class="sm:col-span-full">{form.error}</Alert>{/if}
			<Label>{t('profile.documents.documentType')}<Select name="documentType" value={kept?.documentType ?? 'P'}>{#each data.documentTypes as t (t.code)}<option value={t.code}>{t.label}</option>{/each}</Select></Label>
			<Label>{t('profile.documents.issuingState')}<CountrySelect name="issuingCountry" required value={kept?.issuingCountry ?? nationality} options={world} scopeLabel={scopeWorld} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
			<Label>{t('profile.documents.documentNumber')}<Input name="number" required value={kept?.number ?? ''} dir="ltr" /></Label>
			<Label>{t('profile.documents.expiryDate')}<DatePicker name="expiresOn" required value={kept?.expiresOn ?? ''} min={tomorrow} locale={data.locale} placeholder={t('date.choose')} /></Label>
			{#if !embedded}
				<div class="sm:col-span-full">
					<Button type="submit" variant={activeDocument ? 'outline' : 'default'}>{t('profile.documents.add')}</Button>
				</div>
			{/if}
		</svelte:element>
		<p class="text-xs text-muted-foreground">{t('profile.documents.testNumbers')}</p>
	</CardContent>
</Card>