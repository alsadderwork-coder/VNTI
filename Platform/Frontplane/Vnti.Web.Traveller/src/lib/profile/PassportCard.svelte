<!--
	ADR-063: shared by the profile page and the guided application (walkthrough items 15 and 18).
	ADR-077 (Ahmad 24 December 2026): a traveller has one passport. Until the identity check its fields can be corrected
	or the passport removed; afterwards it is shown as verified, and a new one replaces it and is verified again. The
	fields belong to the caller's form and its one Save button (22 December 2026). Passports that were replaced are
	history: only the profile page shows them.
-->
<script lang="ts">
	import { BadgeCheck, BookUser, RefreshCw, Trash2 } from '@lucide/svelte';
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
	import Alert from '@vnti/ui/alert.svelte';
	import DatePicker from '@vnti/ui/date-picker.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import FormDialog from '@vnti/ui/form-dialog.svelte';
	import { worldCountryOptions } from '@vnti/ui/countries';
	import { i18n } from '#lib/i18n.js';
	import type { Locale } from '@vnti/ui/i18n';
	import type { ProfileView } from '#lib/types.js';
	import { selectClass } from '@vnti/ui/select.svelte';
	import PassportPage from './PassportPage.svelte';
	import { beforeIdentityCheck } from './documents.js';

	let {
		data,
		form,
		history = false
	}: {
		data: { profile: ProfileView; locale: Locale };
		form?: { section?: string; error?: string; saved?: boolean; removed?: string } | null;
		/** Shows the passports that were replaced. */
		history?: boolean;
	} = $props();

	const profile = $derived(data.profile);
	const { t, f, country } = $derived(i18n(data.locale));
	const world = $derived(worldCountryOptions(data.locale));
	const tomorrow = new Date(Date.now() + 86_400_000).toISOString().slice(0, 10);
	const passport = $derived(profile.documents.find((d) => d.status === 'Active' && d.documentType === 'P'));
	const previous = $derived(profile.documents.filter((d) => d.status !== 'Active' && d.documentType === 'P'));
	const nationality = $derived(profile.registeredNationality ?? profile.personal?.nationality ?? '');
	const open = $derived(beforeIdentityCheck(profile));
	const refused = $derived(form?.section === 'document' ? form.error : undefined);
	let replacing = $state(false);
	let removing = $state(false);
	// A saved replacement is the passport in use, waiting for its identity check: back to the plain fields.
	$effect(() => {
		if (open || form?.saved) replacing = false;
	});
	$effect(() => {
		if (form?.removed === 'P') toast.success(t('profile.passport.removed'));
	});
	// The fields show the passport in use so that it can be corrected; a replacement starts empty.
	const kept = $derived(open ? passport : undefined);
	// ADR-079: asked, never assumed. A passport without a chip is checked by an officer, so it needs a picture of its page.
	let chip = $derived(kept ? (kept.withoutChip ? 'no' : 'yes') : '');
	const check = $derived(profile.passportCheck);
	const officerNote = $derived(profile.status === 'CorrectionRequired' && (check?.status === 'PictureRequested' || check?.status === 'Refused') ? check : null);
</script>

<Card>
	<CardHeader icon={BookUser}>
		<CardTitle>{t('profile.passport.title')}</CardTitle>
		<CardDescription>{t(open ? 'profile.passport.lead' : 'profile.passport.leadVerified')}</CardDescription>
	</CardHeader>
	<CardContent class="grid gap-4">
		{#if refused}<Alert variant="destructive" formError>{refused}</Alert>{/if}

		{#if officerNote}
			<Alert variant="destructive" title={t(officerNote.status === 'Refused' ? 'profile.passport.refused' : 'profile.passport.newPicture')}>{officerNote.note}</Alert>
		{/if}

		{#if passport && !open}
			<div class="flex flex-wrap items-center gap-x-8 gap-y-3 rounded-lg border bg-muted/40 p-3 text-sm">
				{#if profile.status === 'Active'}<BadgeCheck class="size-5 shrink-0 text-success" aria-hidden="true" />{/if}
				<div><div class="text-xs text-muted-foreground">{t('profile.passport.number')}</div><div class="font-mono" dir="ltr">{passport.number ?? passport.numberMasked}</div></div>
				<div><div class="text-xs text-muted-foreground">{t('profile.passport.issuer')}</div><div>{country(passport.issuingCountry)}</div></div>
				<div><div class="text-xs text-muted-foreground">{t('profile.documents.expiryDate')}</div><div>{f.date(passport.expiresOn)}</div></div>
				{#if passport.withoutChip}<div><div class="text-xs text-muted-foreground">{t('profile.passport.chip')}</div><div>{t('profile.passport.chipNo')}</div></div>{/if}
				{#if !replacing && profile.status === 'Active'}<Button type="button" variant="outline" size="sm" class="ms-auto" onclick={() => (replacing = true)}><RefreshCw class="size-4" />{t('profile.passport.change')}</Button>{/if}
			</div>
			{#if passport.withoutChip && !passport.hasPagePicture && !replacing}<PassportPage {t} />{/if}
		{/if}

		{#if open || !passport || replacing}
			{#if replacing}<Alert>{t('profile.passport.changeNote')}</Alert>{/if}
			<div class="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
				<input type="hidden" name="documentType" value="P" />
				<Label>{t('profile.passport.issuer')}<CountrySelect name="issuingCountry" required value={kept?.issuingCountry ?? nationality} options={world} scopeLabel={t('country.scope.world')} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
				<Label>{t('profile.passport.number')}<Input name="number" required value={kept?.number ?? ''} dir="ltr" autocomplete="off" /></Label>
				<Label>{t('profile.documents.expiryDate')}<DatePicker name="expiresOn" required value={kept?.expiresOn ?? ''} min={tomorrow} locale={data.locale} placeholder={t('date.choose')} /></Label>
				<Label class="sm:col-span-2 lg:col-span-3">{t('profile.passport.chipQuestion')}
					<select name="chip" required class={selectClass} bind:value={chip}>
						<option value="">{t('apply.choose')}</option>
						<option value="yes">{t('profile.passport.chipYes')}</option>
						<option value="no">{t('profile.passport.chipNo')}</option>
					</select>
					<span class="text-xs font-normal text-muted-foreground">{t('profile.passport.chipHelp')}</span>
				</Label>
			</div>
			{#if chip === 'no'}<PassportPage {t} href={kept?.withoutChip && kept.hasPagePicture ? `/files/passport-page/${kept.id}` : null} />{/if}
			<div class="flex flex-wrap items-center justify-between gap-2">
				<p class="text-xs text-muted-foreground">{t('profile.documents.testNumbers')}</p>
				{#if replacing}
					<Button type="button" variant="ghost" size="sm" onclick={() => (replacing = false)}>{t('profile.passport.keep')}</Button>
				{:else if passport}
					<Button type="button" variant="ghost" size="sm" class="text-destructive hover:text-destructive" onclick={() => (removing = true)}><Trash2 class="size-4" />{t('profile.passport.remove')}</Button>
				{/if}
			</div>
		{/if}

		{#if history && previous.length}
			<details class="rounded-lg border px-3 py-2 text-sm">
				<summary class="font-medium">{t('profile.passport.previous', { count: previous.length })}</summary>
				<p class="mt-2 mb-2 text-xs text-muted-foreground">{t('profile.passport.previousNote')}</p>
				<Table columns={[t('profile.passport.number'), t('profile.passport.issuer'), t('profile.documents.expiryDate'), t('profile.passport.added')]}>
					{#each previous as doc (doc.id)}
						<tr>
							<td class="font-mono"><span dir="ltr">{doc.numberMasked}</span></td>
							<td>{country(doc.issuingCountry)}</td>
							<td>{f.date(doc.expiresOn)}</td>
							<td>{f.dateTime(doc.addedAt)}</td>
						</tr>
					{/each}
				</Table>
			</details>
		{/if}
	</CardContent>
</Card>

{#if passport && open}
	<FormDialog bind:open={removing} title={t('profile.passport.remove')} description={t('profile.passport.removeBody')} action="?/documentRemove" hidden={{ id: passport.id, documentType: 'P' }} submitLabel={t('profile.passport.remove')} cancelLabel={t('ui.cancel')} variant="destructive" />
{/if}
