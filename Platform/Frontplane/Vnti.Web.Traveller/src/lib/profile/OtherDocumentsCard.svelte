<!--
	ADR-033, ADR-077: identity documents that are not the passport (a national identity card, a residence permit). A
	destination receives one only when its service accepts it. Kept apart from the passport, of which there is one.
-->
<script lang="ts">
	import { IdCard, Plus, Trash2 } from '@lucide/svelte';
	import { toast } from 'svelte-sonner';
	import Table from '@vnti/ui/table.svelte';
	import Card from '@vnti/ui/card.svelte';
	import CardHeader from '@vnti/ui/card-header.svelte';
	import CardTitle from '@vnti/ui/card-title.svelte';
	import CardDescription from '@vnti/ui/card-description.svelte';
	import CardContent from '@vnti/ui/card-content.svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Button from '@vnti/ui/button.svelte';
	import Select from '@vnti/ui/select.svelte';
	import DatePicker from '@vnti/ui/date-picker.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import { worldCountryOptions } from '@vnti/ui/countries';
	import { i18n } from '#lib/i18n.js';
	import type { Locale } from '@vnti/ui/i18n';
	import type { DocumentTypeView, ProfileView } from '#lib/types.js';

	let { data, form }: { data: { profile: ProfileView; locale: Locale; documentTypes: DocumentTypeView[] }; form?: { removed?: string } | null } = $props();
	const { t, f, country } = $derived(i18n(data.locale));
	const types = $derived(data.documentTypes.filter((d) => d.code !== 'P'));
	const documents = $derived(data.profile.documents.filter((d) => d.status === 'Active' && d.documentType !== 'P'));
	const labelOf = (code: string) => data.documentTypes.find((d) => d.code === code)?.label ?? code;
	const nationality = $derived(data.profile.registeredNationality ?? data.profile.personal?.nationality ?? '');
	const tomorrow = new Date(Date.now() + 86_400_000).toISOString().slice(0, 10);
	let adding = $state(false);
	let removing = $state<string | null>(null);
	$effect(() => {
		if (form?.removed && form.removed !== 'P') toast.success(t('profile.other.removed'));
	});
</script>

{#if types.length || documents.length}
	<Card>
		<CardHeader icon={IdCard}>
			<CardTitle>{t('profile.other.title')}</CardTitle>
			<CardDescription>{t('profile.other.lead')}</CardDescription>
		</CardHeader>
		<CardContent class="grid gap-3">
			{#if documents.length}
				<Table columns={[t('profile.documents.type'), t('profile.documents.number'), t('profile.documents.issuer'), t('profile.documents.expires'), { label: t('ui.actions'), actions: true }]}>
					{#each documents as doc (doc.id)}
						<tr>
							<td>{labelOf(doc.documentType)}</td>
							<td class="font-mono"><span dir="ltr">{doc.numberMasked}</span></td>
							<td>{country(doc.issuingCountry)}</td>
							<td>{f.date(doc.expiresOn)}</td>
							<td class="actions"><Button type="button" variant="ghost" size="sm" onclick={() => (removing = doc.id)}><Trash2 class="size-4" />{t('profile.other.remove')}</Button></td>
						</tr>
					{/each}
				</Table>
			{/if}
			{#if types.length}<div><Button type="button" variant="outline" size="sm" onclick={() => (adding = true)}><Plus class="size-4" />{t('profile.other.add')}</Button></div>{/if}
		</CardContent>
	</Card>

	<FormDialog bind:open={adding} title={t('profile.other.add')} description={t('profile.other.addBody')} action="?/document" submitLabel={t('profile.other.save')} cancelLabel={t('ui.cancel')}>
		<Label>{t('profile.documents.documentType')}<Select name="documentType" required>{#each types as d (d.code)}<option value={d.code}>{d.label}</option>{/each}</Select></Label>
		<Label>{t('profile.passport.issuer')}<CountrySelect name="issuingCountry" required value={nationality} options={worldCountryOptions(data.locale)} scopeLabel={t('country.scope.world')} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
		<Label>{t('profile.documents.documentNumber')}<Input name="number" required dir="ltr" autocomplete="off" /></Label>
		<Label>{t('profile.documents.expiryDate')}<DatePicker name="expiresOn" required min={tomorrow} locale={data.locale} placeholder={t('date.choose')} /></Label>
	</FormDialog>
	<FormDialog
		bind:open={() => removing !== null, (o) => { if (!o) removing = null; }}
		title={t('profile.other.remove')}
		description={t('profile.other.removeBody')}
		action="?/documentRemove"
		hidden={{ id: removing, documentType: documents.find((d) => d.id === removing)?.documentType }}
		submitLabel={t('profile.other.remove')}
		cancelLabel={t('ui.cancel')}
		variant="destructive" />
{/if}
