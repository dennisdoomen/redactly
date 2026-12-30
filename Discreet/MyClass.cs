namespace Discreet;

public class MyClass
{
    /// <summary>
    /// The word that starts every greeting.
    /// </summary>
    public string Prefix { get; set; } = "Hello";

    /// <summary>
    /// Returns a greeting for the given name. This is a sample member that you can replace with your own code.
    /// </summary>
    public string Greet(string name)
    {
        return $"{Prefix}, {name}!";
    }
}
