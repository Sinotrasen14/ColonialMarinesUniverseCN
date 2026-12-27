cmu-admin-music-list = CMUCN Music list
cmu-admin-music-list-search = Search by name...
cmu-admin-music-list-count = {$shown} / {$total}
cmu-admin-music-list-preview = Preview
cmu-admin-music-list-stop = Stop
cmu-admin-music-list-play-govfor-ship = Play to the GovFor ship
cmu-admin-music-list-play-planet = Play to the planet
cmu-admin-music-list-play-everyone = Play to everyone
cmu-admin-music-list-target-govfor-ship = the GovFor ship
cmu-admin-music-list-target-planet = the planet
cmu-admin-music-list-target-everyone = everyone
cmu-admin-music-list-now-playing = Now playing
cmu-admin-music-list-nothing-playing = Nothing playing
cmu-admin-music-list-nobody = Nobody is on {$target}: {$track} was not played.
cmu-admin-music-list-played = Played {$track} to {$target} ({$count} { $count ->
        [one] player
       *[other] players
    }){ $skipped ->
        [0] .
       *[other] ; {$skipped} still listening to another track were skipped.
    }
cmu-admin-music-list-all-listening = Everyone on {$target} is still listening to another track ({$skipped}): {$track} was not played.

cmd-cmumusiclist-desc = Opens the admin music list.
cmd-cmumusiclist-help = Usage: cmumusiclist
