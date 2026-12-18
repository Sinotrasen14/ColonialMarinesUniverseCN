## Punctuation verbs
cmu-chat-speech-verb-suffix-demand = ?!
cmu-chat-speech-verb-suffix-demand-alt = !?
cmu-chat-speech-verb-suffix-sing = ~
cmu-chat-speech-verb-name-demand = 命令式
cmu-chat-speech-verb-demand = 命令道
cmu-chat-speech-verb-name-sing = 歌唱式
cmu-chat-speech-verb-sing = 唱道

## |tone| tags on whispers. Say lines put the tone after the verb instead: "says quietly,".
cmu-chat-entity-whisper-tone-wrap-message = [font size=13][italic][BubbleHeader][Name]{$entityName}[/Name][/BubbleHeader] 低语{$tone}，{ chat-manager-speech-double-quote-begin }[BubbleContent]{$message}[/BubbleContent]{ chat-manager-speech-double-quote-end }[/italic][/font]

## Radio emotes: ;*crackles to life. "Can anyone hear me?"
cmu-chat-radio-emote-wrap = [color={$color}][font={$fontType} size={$fontSize}]{$channel} [bold]{$name}[/bold] [italic]{$message}[/italic][/font][/color]

## Subtle emotes
cmd-subtle-desc = 执行一个只有紧挨着你的人才能看到的动作。
cmd-subtle-help = 用法：subtle <action>
cmu-chat-subtle-ghost = 幽灵无法执行细微表情动作。
cmu-chat-subtle-wrap-message = [italic][color=#B0A4C8]{ PROPER($entity) ->
    *[false] {$entityName} {$message}
     [true] {CAPITALIZE($entityName)} {$message}
    }[/color][/italic] [font size=10][color=#8A8A8A]（细微）[/color][/font]