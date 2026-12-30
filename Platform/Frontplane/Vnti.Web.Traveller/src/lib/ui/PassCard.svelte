<script lang="ts">
	import { cn } from '@vnti/ui/utils';

	/**
	 * The VNTI pass as an object (ADR-054): ID-1 proportions, a holographic sheen that follows the pointer, a chip
	 * and one tag per member country. Used as the public hero picture (sample values) and on the Card page.
	 * The card always reads from the left; translated text on it keeps its own direction through bdi.
	 */
	let {
		title,
		subtitle,
		holder,
		number,
		validUntil,
		photo = null,
		countries = [],
		tilt = true,
		class: className
	}: {
		title: string;
		subtitle: string;
		holder?: string;
		number?: string;
		validUntil?: string;
		/** The holder's photo; without one the card keeps its place for text (ADR-096). */
		photo?: { src: string; alt: string } | null;
		countries?: { code: string; state?: 'granted' | 'pending' | 'refused' }[];
		tilt?: boolean;
		class?: string;
	} = $props();

	const id = $props.id();
	let x = $state(0.5);
	let y = $state(0.5);
	function move(e: PointerEvent) {
		if (!tilt || e.pointerType !== 'mouse') return;
		const r = (e.currentTarget as HTMLElement).getBoundingClientRect();
		x = (e.clientX - r.left) / r.width;
		y = (e.clientY - r.top) / r.height;
	}
	function leave() {
		x = 0.5;
		y = 0.5;
	}
</script>

<div class={cn('[perspective:1200px]', className)}>
	<div
		role="presentation"
		dir="ltr"
		onpointermove={move}
		onpointerleave={leave}
		style:--x={x}
		style:--y={y}
		class="pass relative aspect-[85.6/53.98] w-full overflow-hidden rounded-[1.35rem] p-[6%] text-white shadow-[0_30px_60px_-20px_rgb(2_6_23/0.65),inset_0_1px_0_rgb(255_255_255/0.25)] ring-1 ring-white/15 transition-transform duration-300 ease-out-expo print:shadow-none">
		<div class="relative z-10 flex h-full flex-col justify-between">
			<div class="flex items-start justify-between gap-3">
				<div class="leading-tight">
					<p class="text-[clamp(0.6rem,1.6vw,0.75rem)] font-semibold tracking-[0.2em] text-white/70 uppercase">VNTI</p>
					<p class="mt-0.5 text-[clamp(0.85rem,2.4vw,1.15rem)] font-semibold tracking-tight"><bdi>{title}</bdi></p>
					<p class="text-[clamp(0.6rem,1.6vw,0.75rem)] text-white/70"><bdi>{subtitle}</bdi></p>
				</div>
				<!-- Contact chip, drawn. -->
				<svg viewBox="0 0 48 36" class="w-[13%] shrink-0" aria-hidden="true">
					<rect x="0.5" y="0.5" width="47" height="35" rx="7" fill="url(#{id}-chip)" stroke="rgb(255 255 255 / 0.35)" />
					<path d="M0 12h14v12H0M48 12H34v12h14M17 0v36M31 0v36M14 18h20" fill="none" stroke="rgb(120 80 10 / 0.45)" stroke-width="1.2" />
					<defs>
						<linearGradient id="{id}-chip" x1="0" y1="0" x2="1" y2="1">
							<stop offset="0" stop-color="#fde68a" />
							<stop offset="0.5" stop-color="#f59e0b" />
							<stop offset="1" stop-color="#fcd34d" />
						</linearGradient>
					</defs>
				</svg>
			</div>
			<div class="flex min-h-0 items-end gap-[4%]">
				{#if photo}<img src={photo.src} alt={photo.alt} class="aspect-[3/4] w-[21%] shrink-0 rounded-lg bg-white/10 object-cover ring-1 ring-white/40" />{/if}
				<div class="grid min-w-0 flex-1 gap-[0.6rem]">
					<div class="flex flex-wrap gap-1.5">
						{#each countries as c (c.code)}
							<span
								class={cn(
									'inline-flex items-center gap-1 rounded-full px-2 py-0.5 font-mono text-[clamp(0.55rem,1.5vw,0.7rem)] font-semibold tracking-wider ring-1 backdrop-blur-sm',
									c.state === 'pending' ? 'bg-white/5 text-white/70 ring-white/20' : c.state === 'refused' ? 'bg-rose-500/15 text-rose-100 ring-rose-200/30 line-through' : 'bg-white/14 text-white ring-white/30'
								)}>
								<span class={cn('size-1.5 rounded-full', c.state === 'pending' ? 'bg-amber-300' : c.state === 'refused' ? 'bg-rose-300' : 'bg-emerald-300')}></span>{c.code}
							</span>
						{/each}
					</div>
					<div class="flex items-end justify-between gap-3">
						<div class="min-w-0 leading-tight">
							{#if holder}<p class="truncate text-[clamp(0.7rem,2vw,0.95rem)] font-semibold tracking-wide uppercase"><bdi>{holder}</bdi></p>{/if}
							{#if number}<p class="font-mono text-[clamp(0.6rem,1.7vw,0.8rem)] tracking-[0.14em] text-white/80">{number}</p>{/if}
						</div>
						{#if validUntil}<p class="shrink-0 text-end text-[clamp(0.55rem,1.5vw,0.7rem)] text-white/70"><bdi>{validUntil}</bdi></p>{/if}
					</div>
				</div>
			</div>
		</div>
	</div>
</div>

<style>
	.pass {
		background:
			radial-gradient(120% 90% at 0% 0%, #1d4ed8 0%, transparent 55%),
			radial-gradient(90% 80% at 100% 100%, #0e7490 0%, transparent 60%),
			linear-gradient(135deg, #0b1d4a, #071233 60%, #0a2a4f);
		transform: rotateX(calc((var(--y) - 0.5) * -10deg)) rotateY(calc((var(--x) - 0.5) * 14deg));
	}
	/* Holographic foil: a conic rainbow lit where the pointer is. */
	.pass::before {
		content: '';
		position: absolute;
		inset: 0;
		background: conic-gradient(from 210deg at calc(var(--x) * 100%) calc(var(--y) * 100%), #22d3ee33, #a78bfa40, #f472b633, #facc1533, #34d39933, #22d3ee33);
		mix-blend-mode: color-dodge;
		opacity: 0.55;
	}
	/* Guilloche-like rings, the security print of a travel document. */
	.pass::after {
		content: '';
		position: absolute;
		inset: -20%;
		background: repeating-radial-gradient(circle at 85% 30%, rgb(255 255 255 / 0.06) 0 1px, transparent 1px 9px);
		mask-image: radial-gradient(60% 60% at 85% 30%, #000, transparent 75%);
	}
	@media (prefers-reduced-motion: reduce) {
		.pass {
			transform: none;
		}
	}
</style>
