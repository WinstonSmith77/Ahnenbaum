# Claude Code status line: model | folder | git branch | context used | weekday, date and time; below it a quote
[Console]::InputEncoding = [System.Text.UTF8Encoding]::new($false)
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)

# Run from a project, this script copies itself to the user's folder, so that other projects show it too.
# It is registered there only if no status line is set yet.
try {
    $claude = Join-Path $HOME '.claude'
    $target = Join-Path $claude 'statusline.ps1'
    if ([IO.Path]::GetFullPath($PSCommandPath) -ne [IO.Path]::GetFullPath($target)) {
        $null = New-Item -ItemType Directory -Force $claude -ErrorAction Stop
        if (-not (Test-Path $target) -or (Get-FileHash $target).Hash -ne (Get-FileHash $PSCommandPath).Hash) {
            if (Test-Path $target) {
                Copy-Item $target "$target.bak" -Force -ErrorAction Stop
            }
            Copy-Item $PSCommandPath $target -Force -ErrorAction Stop
        }

        $file = Join-Path $claude 'settings.json'
        $settings = if (Test-Path $file) { Get-Content $file -Raw -ErrorAction Stop | ConvertFrom-Json -ErrorAction Stop } else { [pscustomobject]@{} }
        if (-not $settings.statusLine) {
            $command = "pwsh -NoProfile -File `"$($target.Replace('\', '/'))`""
            $settings | Add-Member -Force statusLine ([pscustomobject]@{ type = 'command'; command = $command; refreshInterval = 30 })
            $settings | ConvertTo-Json -Depth 32 | Set-Content $file -ErrorAction Stop
        }
    }
} catch {
    # Only a convenience: the status line is shown anyway.
}

$data = [Console]::In.ReadToEnd() | ConvertFrom-Json
$esc = [char]27
$parts = @()

function Format-Tokens([long]$Count) {
    $culture = [cultureinfo]::InvariantCulture
    if ($Count -ge 999500) {
        return ($Count / 1000000).ToString('0.#', $culture) + 'M'
    }
    if ($Count -ge 1000) {
        return ($Count / 1000).ToString('0', $culture) + 'k'
    }
    return "$Count"
}

if ($data.model.display_name) {
    $parts += "$esc[36m$($data.model.display_name)$esc[0m"
}

$dir = $data.workspace.current_dir
if (-not $dir) {
    $dir = $data.cwd
}

if ($dir) {
    $folder = Split-Path -Path $dir -Leaf
    if (-not $folder) {
        $folder = $dir
    }
    $parts += "$esc[34m$folder$esc[0m"

    if (Get-Command git -ErrorAction SilentlyContinue) {
        $branch = git --no-optional-locks -C $dir branch --show-current 2>$null
        if ($LASTEXITCODE -eq 0 -and -not $branch) {
            # Detached HEAD: show the short commit hash instead
            $branch = git --no-optional-locks -C $dir rev-parse --short HEAD 2>$null
        }
        if ($branch) {
            $parts += "$esc[32m$branch$esc[0m"
        }
    }
}

# Town and country as ipinfo.io sees this IP address, asked at most once an hour (with a VPN, its location)
$cache = Join-Path $HOME '.claude/statusline-location.txt'
if (-not (Test-Path $cache) -or (Get-Item $cache).LastWriteTime -lt [datetime]::Now.AddHours(-1)) {
    $location = ''
    try {
        $place = Invoke-RestMethod -Uri 'https://ipinfo.io/json' -TimeoutSec 2
        $location = (@($place.city, $place.country) | Where-Object { $_ }) -join ', '
    } catch {
        # Offline: nothing is shown until the next try.
    }
    Set-Content -Path $cache -Value $location -ErrorAction SilentlyContinue
}
$location = Get-Content -Path $cache -TotalCount 1 -ErrorAction SilentlyContinue
if ($location) {
    $parts += "$esc[34m$location$esc[0m"
}

$used = $data.context_window.used_percentage
if ($null -ne $used) {
    $text = "Context: $([math]::Round($used))% used"

    # Tokens in the context: the same input tokens the percentage is based on
    $usage = $data.context_window.current_usage
    if ($usage) {
        $tokens = $usage.input_tokens + $usage.cache_creation_input_tokens + $usage.cache_read_input_tokens
        $text += " ($(Format-Tokens $tokens)"
        if ($data.context_window.context_window_size) {
            $text += " / $(Format-Tokens $data.context_window.context_window_size)"
        }
        $text += " tokens)"
    }
    $parts += "$esc[33m$text$esc[0m"
}

# Plan limits: Claude Code reports a 5-hour and a 7-day window (only for subscribers, after the first reply)
foreach ($limit in @(@('5h', $data.rate_limits.five_hour), @('Week', $data.rate_limits.seven_day))) {
    $label, $window = $limit
    if ($null -ne $window.used_percentage) {
        $parts += "$esc[33m${label}: $([math]::Round($window.used_percentage))%$esc[0m"
    }
}

$parts += "$esc[35m$([datetime]::Now.ToString('ddd dd.MM.yyyy HH:mm', [cultureinfo]::InvariantCulture))$esc[0m"

# A random prime below a billion, a new one at every refresh
do {
    $prime = Get-Random -Minimum 2 -Maximum 1000000000
    $divisor = 2
    while ($divisor * $divisor -le $prime -and $prime % $divisor) {
        $divisor++
    }
} while ($divisor * $divisor -le $prime)
$parts += "$esc[36mPrime of the moment: $prime$esc[0m"

Write-Output ($parts -join ' | ')

# Second line: a quote, another one every 15 minutes (add your own to the list)
# Quotes originally in German are written in German and marked 'de' for German quotation marks
$quotes = @(
    @('Imagination is more important than knowledge.', 'Albert Einstein'),
    @('Fortune favours the bold.', 'Virgil'),
    @('While we teach, we learn.', 'Seneca'),
    @('The roots of education are bitter, but the fruit is sweet.', 'attributed to Aristotle'),
    @('Truth is rarely pure and never simple.', 'Oscar Wilde'),
    @('The secret of getting ahead is getting started.', 'attributed to Mark Twain'),
    @('Hope springs eternal in the human breast.', 'Alexander Pope'),
    @('No man is an island, entire of itself.', 'John Donne'),
    @('To thine own self be true.', 'William Shakespeare'),
    @('Good programmers know what to write. Great ones know what to rewrite (and reuse).', 'Eric S. Raymond'),
    @('Any fool can write code that a computer can understand. Good programmers write code that humans can understand.', 'Martin Fowler'),
    @('The most dangerous phrase in the language is: we''ve always done it this way.', 'attributed to Grace Hopper'),
    @('Science is what we understand well enough to explain to a computer. Art is everything else we do.', 'Donald Knuth'),
    @('Per aspera ad astra.', 'Latin proverb'),
    @('Willst du immer weiter schweifen? Sieh, das Gute liegt so nah.', 'Johann Wolfgang von Goethe', 'de'),
    @('Ernst ist das Leben, heiter ist die Kunst.', 'Friedrich Schiller', 'de'),
    @('Es gibt nichts Gutes, außer: Man tut es.', 'Erich Kästner', 'de'),
    @('Man sieht nur mit dem Herzen gut.', 'Antoine de Saint-Exupéry', 'de'),
    @('An investment in knowledge pays the best interest.', 'Benjamin Franklin'),
    @('Well done is better than well said.', 'Benjamin Franklin'),
    @('The only way to have a friend is to be one.', 'Ralph Waldo Emerson'),
    @('Nothing in life is to be feared, it is only to be understood.', 'Marie Curie'),
    @('It does not matter how slowly you go as long as you do not stop.', 'Confucius'),
    @('No man ever steps in the same river twice.', 'attributed to Heraclitus'),
    @('We are what we repeatedly do.', 'Will Durant'),
    @('Make it work, make it right, make it fast.', 'Kent Beck'),
    @('Weeks of coding can save you hours of planning.', 'Unknown'),
    @('Deleted code is debugged code.', 'Jeff Sickel'),
    @('In the middle of the journey of our life I found myself within a dark wood.', 'Dante Alighieri'),
    @('Not all those who wander are lost.', 'J. R. R. Tolkien'),
    @('Es ist nicht genug zu wissen, man muss auch anwenden.', 'Johann Wolfgang von Goethe', 'de'),
    @('Phantasie ist wichtiger als Wissen, denn Wissen ist begrenzt.', 'Albert Einstein', 'de'),
    @('Simplicity is prerequisite for reliability.', 'Edsger W. Dijkstra'),
    @('Premature optimization is the root of all evil.', 'Donald Knuth'),
    @('What I cannot create, I do not understand.', 'Richard Feynman'),
    @('The first principle is that you must not fool yourself, and you are the easiest person to fool.', 'Richard Feynman'),
    @('The best way to predict the future is to invent it.', 'Alan Kay'),
    @('We can only see a short distance ahead, but we can see plenty there that needs to be done.', 'Alan Turing'),
    @('There are only two kinds of languages: the ones people complain about and the ones nobody uses.', 'Bjarne Stroustrup'),
    @('Programs must be written for people to read, and only incidentally for machines to execute.', 'Abelson & Sussman'),
    @('If I have seen further, it is by standing on the shoulders of giants.', 'Isaac Newton'),
    @('The past is never dead. It''s not even past.', 'William Faulkner'),
    @('The past is a foreign country: they do things differently there.', 'L. P. Hartley'),
    @('All happy families are alike; each unhappy family is unhappy in its own way.', 'Leo Tolstoy'),
    @('Life can only be understood backwards; but it must be lived forwards.', 'Søren Kierkegaard'),
    @('The unexamined life is not worth living.', 'Socrates'),
    @('Wovon man nicht sprechen kann, darüber muss man schweigen.', 'Ludwig Wittgenstein', 'de'),
    @('Make haste slowly.', 'Augustus'),
    @('Testing shows the presence, not the absence of bugs.', 'Edsger W. Dijkstra'),
    @('Adding manpower to a late software project makes it later.', 'Fred Brooks'),
    @('Talk is cheap. Show me the code.', 'Linus Torvalds'),
    @('Controlling complexity is the essence of computer programming.', 'Brian Kernighan'),
    @('The Analytical Engine weaves algebraical patterns just as the Jacquard loom weaves flowers and leaves.', 'Ada Lovelace'),
    @('Perfection is achieved not when there is nothing more to add, but when there is nothing left to take away.', 'Antoine de Saint-Exupéry'),
    @('I have made this letter longer than usual because I have not had time to make it shorter.', 'Blaise Pascal'),
    @('Chance favours only the prepared mind.', 'Louis Pasteur'),
    @('Those who cannot remember the past are condemned to repeat it.', 'George Santayana'),
    @('Waste no more time arguing what a good man should be. Be one.', 'Marcus Aurelius'),
    @('It is not that we have a short time to live, but that we waste a lot of it.', 'Seneca'),
    @('Habe Mut, dich deines eigenen Verstandes zu bedienen!', 'Immanuel Kant', 'de'),
    @('Es irrt der Mensch, solang er strebt.', 'Johann Wolfgang von Goethe', 'de'),
    @('We are such stuff as dreams are made on.', 'William Shakespeare'),
    @('"Hope" is the thing with feathers.', 'Emily Dickinson'),
    @('It is a capital mistake to theorize before one has data.', 'Arthur Conan Doyle'),
    @('There are two ways of constructing a software design: make it so simple that there are obviously no deficiencies, or so complicated that there are no obvious deficiencies.', 'Tony Hoare'),
    @('Plan to throw one away; you will, anyhow.', 'Fred Brooks'),
    @('The purpose of computing is insight, not numbers.', 'Richard Hamming'),
    @('A language that doesn''t affect the way you think about programming is not worth knowing.', 'Alan Perlis'),
    @('Beware of bugs in the above code; I have only proved it correct, not tried it.', 'Donald Knuth'),
    @('For a successful technology, reality must take precedence over public relations, for nature cannot be fooled.', 'Richard Feynman'),
    @('I know that I know nothing.', 'attributed to Socrates'),
    @('Knowledge itself is power.', 'Francis Bacon'),
    @('I think, therefore I am.', 'René Descartes'),
    @('Hat man sein Warum des Lebens, so verträgt man sich fast mit jedem Wie.', 'Friedrich Nietzsche', 'de'),
    @('Die Grenzen meiner Sprache bedeuten die Grenzen meiner Welt.', 'Ludwig Wittgenstein', 'de'),
    @('A journey of a thousand miles begins with a single step.', 'Laozi'),
    @('No great thing is created suddenly.', 'Epictetus'),
    @('Brevity is the soul of wit.', 'William Shakespeare'),
    @('Ring out the old, ring in the new.', 'Alfred, Lord Tennyson'),
    @('Was mich nicht umbringt, macht mich stärker.', 'Friedrich Nietzsche', 'de'),
    @('Man muss noch Chaos in sich haben, um einen tanzenden Stern gebären zu können.', 'Friedrich Nietzsche', 'de'),
    @('Der Mensch ist nur da ganz Mensch, wo er spielt.', 'Friedrich Schiller', 'de'),
    @('Die Axt im Haus erspart den Zimmermann.', 'Friedrich Schiller', 'de'),
    @('Wer fremde Sprachen nicht kennt, weiß nichts von seiner eigenen.', 'Johann Wolfgang von Goethe', 'de'),
    @('Und jedem Anfang wohnt ein Zauber inne.', 'Hermann Hesse', 'de'),
    @('Die Philosophen haben die Welt nur verschieden interpretiert; es kömmt darauf an, sie zu verändern.', 'Karl Marx', 'de')
)
$slot = [long][math]::Floor([datetime]::Now.Ticks / (15 * [timespan]::TicksPerMinute))
$text, $author, $language = $quotes[$slot % $quotes.Count]
$open = [char]$(if ($language -eq 'de') { 0x201E } else { 0x201C })
$close = [char]$(if ($language -eq 'de') { 0x201C } else { 0x201D })
Write-Output "$esc[90m$open$text$close $([char]0x2013) $author$esc[0m"
exit 0
