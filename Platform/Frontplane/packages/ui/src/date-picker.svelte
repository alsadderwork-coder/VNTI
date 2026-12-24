<!--
	ADR-063 (walkthrough item 15): a shadcn-style date picker in place of the browser's native picker. A button opens a
	calendar with month and year drop-downs; the chosen date posts as yyyy-mm-dd under `name`, like <input type="date">.
	`min` and `max` (yyyy-mm-dd) grey out the days outside them; the server checks the same rules again.
-->
<script lang="ts">
	import { tick } from 'svelte';
	import { Calendar, Popover } from 'bits-ui';
	import { CalendarDays, ChevronLeft, ChevronRight } from '@lucide/svelte';
	import { parseDate, type DateValue } from '@internationalized/date';
	import { cn } from './utils.js';
	import { inputClass } from './input.svelte';

	let {
		name,
		value = $bindable(''),
		min,
		max,
		required = false,
		disabled = false,
		placeholder = '',
		locale = 'en',
		id,
		class: className
	}: {
		name: string;
		value?: string;
		min?: string;
		max?: string;
		required?: boolean;
		disabled?: boolean;
		placeholder?: string;
		locale?: string;
		id?: string;
		class?: string;
	} = $props();

	const parse = (text: string | undefined): DateValue | undefined => {
		if (!text) return undefined;
		try {
			return parseDate(text.slice(0, 10));
		} catch {
			return undefined;
		}
	};

	let open = $state(false);
	const selected = $derived(parse(value));
	const minValue = $derived(parse(min));
	const maxValue = $derived(parse(max));
	// Opens on the chosen date, else on the nearest allowed month (a birth date opens near the maximum).
	const placeholderDate = $derived(selected ?? maxValue ?? minValue);
	const label = $derived(
		selected ? new Intl.DateTimeFormat(locale, { dateStyle: 'long', timeZone: 'UTC' }).format(new Date(`${selected.toString()}T00:00:00Z`)) : placeholder
	);

	let posted = $state<HTMLInputElement>();

	async function choose(next: DateValue | undefined) {
		value = next ? next.toString() : '';
		if (next) open = false;
		// The field that posts the value changes without an event of its own; form-ux.ts clears its message on this one.
		await tick();
		posted?.dispatchEvent(new Event('change', { bubbles: true }));
	}
</script>

<span class={cn('relative block', className)}>
	<Popover.Root bind:open>
		<Popover.Trigger
			{id}
			{disabled}
			type="button"
			class={cn(inputClass, 'items-center justify-between gap-2 text-start', !selected && 'text-muted-foreground')}
		>
			<span class="truncate">{label}</span>
			<CalendarDays class="size-4 shrink-0 opacity-60" aria-hidden="true" />
		</Popover.Trigger>
		<Popover.Portal to="#overlays">
			<Popover.Content align="start" sideOffset={6} class="z-50 rounded-xl border bg-popover p-3 text-popover-foreground shadow-lift outline-none animate-pop">
				<Calendar.Root
					type="single"
					value={selected}
					onValueChange={(v) => choose(v as DateValue | undefined)}
					placeholder={placeholderDate}
					{minValue}
					{maxValue}
					{locale}
					weekdayFormat="short"
					fixedWeeks
				>
					{#snippet children({ months, weekdays })}
						<Calendar.Header class="flex items-center gap-1">
							<Calendar.PrevButton class="inline-flex size-8 items-center justify-center rounded-md hover:bg-muted rtl:rotate-180" aria-label="Previous month"><ChevronLeft class="size-4" /></Calendar.PrevButton>
							<Calendar.MonthSelect monthFormat="short" aria-label="Month" class="h-8 flex-1 rounded-md border border-input bg-card px-2 text-sm" />
							<Calendar.YearSelect aria-label="Year" class="h-8 rounded-md border border-input bg-card px-2 text-sm" />
							<Calendar.NextButton class="inline-flex size-8 items-center justify-center rounded-md hover:bg-muted rtl:rotate-180" aria-label="Next month"><ChevronRight class="size-4" /></Calendar.NextButton>
						</Calendar.Header>
						{#each months as month (month.value.toString())}
							<Calendar.Grid class="mt-3 w-full border-collapse select-none">
								<Calendar.GridHead>
									<Calendar.GridRow class="flex">
										{#each weekdays as day (day)}
											<Calendar.HeadCell class="w-9 text-xs font-normal text-muted-foreground">{day.slice(0, 2)}</Calendar.HeadCell>
										{/each}
									</Calendar.GridRow>
								</Calendar.GridHead>
								<Calendar.GridBody>
									{#each month.weeks as week, w (w)}
										<Calendar.GridRow class="mt-1 flex">
											{#each week as date (date.toString())}
												<Calendar.Cell {date} month={month.value} class="size-9 p-0 text-center text-sm">
													<Calendar.Day
														class="inline-flex size-9 items-center justify-center rounded-md text-sm transition-colors hover:bg-muted data-[disabled]:pointer-events-none data-[disabled]:opacity-30 data-[outside-month]:text-muted-foreground/50 data-[selected]:bg-primary data-[selected]:font-medium data-[selected]:text-primary-foreground data-[today]:ring-1 data-[today]:ring-ring/60 data-[unavailable]:line-through"
													/>
												</Calendar.Cell>
											{/each}
										</Calendar.GridRow>
									{/each}
								</Calendar.GridBody>
							</Calendar.Grid>
						{/each}
					{/snippet}
				</Calendar.Root>
			</Popover.Content>
		</Popover.Portal>
	</Popover.Root>
	<!-- The value the form posts. A text input (not hidden) so the form checks of ADR-059 see `required`, `min` and `max`. -->
	<input
		bind:this={posted}
		class="pointer-events-none absolute inset-0 -z-10 opacity-0"
		tabindex="-1"
		aria-hidden="true"
		type="date"
		{name}
		{required}
		{disabled}
		{min}
		{max}
		{value}
	/>
</span>
