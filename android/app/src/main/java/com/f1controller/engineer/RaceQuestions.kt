package com.f1controller.engineer

/** One way of asking something, and how it should be understood (a topic name, or "QUIET" and so on). */
data class Phrase(val text: String, val label: String, val target: Target)

/** The question database, race_questions.txt: what the recogniser listens for and what the parser is tested on. */
object RaceQuestions {
    private val CARS = listOf(
        "the car ahead" to Target.AHEAD, "the guy ahead" to Target.AHEAD, "the car in front" to Target.AHEAD,
        "the guy in front" to Target.AHEAD, "the car behind" to Target.BEHIND, "the guy behind" to Target.BEHIND,
        "the leader" to Target.LEADER, "my teammate" to Target.TEAMMATE,
    )
    private val PLACES = NUMBERS.take(22).mapIndexed { i, n -> "p $n" to Target.position(i + 1) }
    private val DRIVERS = DRIVER_WORDS.map { (word, id) -> word to Target.driver(id) }

    val phrases: List<Phrase> by lazy {
        val text = checkNotNull(javaClass.getResourceAsStream("/race_questions.txt")) { "race_questions.txt is missing" }
            .bufferedReader().use { it.readText() }
        parse(text)
    }

    fun parse(text: String): List<Phrase> {
        var label = ""
        var target = ""
        return text.lines().map { it.trim() }.filter { it.isNotEmpty() && !it.startsWith("#") }.flatMap { line ->
            if (line.startsWith("[")) {
                val head = line.trim('[', ']').split(' ')
                label = head[0]
                target = head.getOrElse(1) { "NONE" }
                emptyList()
            } else if (target == CAR) {
                (CARS + PLACES + DRIVERS).map { (name, car) ->
                    // The model has few names with 's, and the parser ignores it
                    Phrase(line.replace("$CAR's", name).replace(CAR, name), label, car)
                }
            } else {
                listOf(Phrase(line, label, Target.named(target)))
            }
        }
    }

    private const val CAR = "{car}"
}
