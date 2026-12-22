<!--
	Ahmad 22 December 2026: the employment status comes first. An employee names the employer and role; the self-employed
	and a business owner or investor name the company; someone not employed, retired or a student names none. Used by the
	profile page and the guided application, inside the caller's form.
-->
<script lang="ts">
	import { untrack } from 'svelte';
	import Input from '@vnti/ui/input.svelte';
	import Label from '@vnti/ui/label.svelte';
	import Select from '@vnti/ui/select.svelte';
	import CountrySelect from '@vnti/ui/country-select.svelte';
	import { worldCountryOptions } from '@vnti/ui/countries';
	import { occupationGroups } from '#lib/profile/occupations.js';
	import { employmentStatuses, namesCompany, needsRole } from '#lib/profile/employment.js';
	import { i18n } from '#lib/i18n.js';
	import type { Locale } from '@vnti/ui/i18n';
	import type { Employer } from '#lib/types.js';

	let { employer, locale, required = false }: { employer: Employer | null; locale: Locale; required?: boolean } = $props();
	const { t } = $derived(i18n(locale));
	const world = $derived(worldCountryOptions(locale));
	// Records saved before the status existed are an employee's.
	let status = $state(untrack(() => (employer ? (employer.status ?? 'employed') : '')));
</script>

<div class="grid gap-4 sm:grid-cols-2">
	<input type="hidden" name="employerHad" value={employer ? '1' : ''} />
	<Label class="sm:col-span-2">{t('profile.employer.status')}
		<Select name="employmentStatus" bind:value={status} {required}>
			<option value="" disabled={required}>{required ? t('profile.employer.statusPlaceholder') : t('profile.employer.statusNone')}</option>
			{#each employmentStatuses as s (s)}<option value={s}>{t(`employment.${s}`)}</option>{/each}
		</Select>
	</Label>
	{#if status && namesCompany(status)}
		<Label>{status === 'employed' ? t('profile.employer.organisation') : t('profile.employer.company')}<Input name="organisation" required maxlength={200} value={employer?.organisation ?? ''} /></Label>
		<Label>{t('profile.employer.role')}{needsRole(status) ? '' : ` ${t('apply.optional')}`}
			<Select name="role" required={needsRole(status)} value={employer?.role ?? ''}>
				<option value="" disabled={needsRole(status)}>{t('profile.employer.rolePlaceholder')}</option>
				{#each occupationGroups as g (g)}<option value={g}>{t(`occupation.${g}`)}</option>{/each}
			</Select>
		</Label>
		<Label class="sm:col-span-2">{t('profile.employer.country')}<CountrySelect name="employerCountry" required value={employer?.country ?? ''} options={world} scopeLabel={t('country.scope.world')} placeholder={t('country.search')} noResults={t('country.none')} /></Label>
	{/if}
</div>
