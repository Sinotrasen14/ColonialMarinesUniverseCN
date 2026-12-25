-solution-vague-fill-level =
    { $fillLevel ->
        [full] [color=white]全满[/color]
        [mostlyfull] [color=#DFDFDF]接近全满[/color]
        [halffull] [color=#C8C8C8]半满[/color]
        [halfempty] [color=#C8C8C8]半空[/color]
        [mostlyempty] [color=#A4A4A4]接近全空[/color]
       *[empty] [color=gray]空[/color]
    }

shared-solution-container-component-on-examine-main-text = 它含有{INDEFINITE($desc)} [color={$color}]{$colorName} {$desc}[/color] { $chemCount ->
    [1] chemical.
   *[other] mixture of chemicals.
    }
examinable-solution-has-recognizable-chemicals = 你能辨认出溶液中的{$recognizedString}。
examinable-solution-on-examine-volume = 所含溶液{ $fillLevel ->
    [exact] holding [color=white]{$current}/{$max}u[/color].
   *[other] [bold]{ -solution-vague-fill-level(fillLevel: $fillLevel) }[/bold].
}
examinable-solution-on-examine-volume-no-max = 所含溶液{ $fillLevel ->
    [exact] holding [color=white]{$current}u[/color].
   *[other] [bold]{ -solution-vague-fill-level(fillLevel: $fillLevel) }[/bold].
}
examinable-solution-on-examine-volume-puddle = 这滩液体{ $fillLevel ->
    [exact] [color=white]{$current}u[/color].
    [full] huge and overflowing!
    [mostlyfull] huge and overflowing!
    [halffull] deep and flowing.
    [halfempty] very deep.
   *[mostlyempty] pooling together.
    [empty] forming multiple small pools.
}
